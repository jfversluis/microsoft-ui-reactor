namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>
/// Spec 908 WX1, PR #29 M1: a declared exclusion's subtree hide (WinUI's port) restores only what is still its own when
/// it's lifted.
/// </summary>
public sealed class SubtreeHideTests
{
    private sealed class Node(string name)
    {
        public string Name { get; } = name;
        public Node? Parent;
        public readonly List<Node> Children = [];
        public object Local = SubtreeHide<Node>.Unset;
        public bool Raw => Local is "raw";

        public Node Add(Node child)
        {
            child.Parent = this;
            Children.Add(child);
            return child;
        }

        public override string ToString() => Name;
    }

    private sealed class Host : ISubtreeHost<Node>
    {
        public IEnumerable<Node> Children(Node node) => node.Children;
        public Node? Parent(Node node) => node.Parent;
        public bool IsHidden(Node node) => node.Raw;
        public object Local(Node node) => node.Local;
        public void Hide(Node node) => node.Local = "raw";
        public void Restore(Node node, object prior) => node.Local = prior;
    }

    private static (SubtreeHide<Node> Hide, Node Root, Node Child, Node Grandchild) Tree()
    {
        var root = new Node("root");
        var child = root.Add(new Node("child"));
        var grandchild = child.Add(new Node("grandchild"));
        return (new SubtreeHide<Node>(new Host()), root, child, grandchild);
    }

    [Fact]
    public void Lifting_RestoresWhatTheExclusionHid()
    {
        var (hide, root, child, grandchild) = Tree();
        child.Local = "content";
        hide.Exclude(root);
        Assert.True(child.Raw && grandchild.Raw);
        Assert.True(hide.Lift(root));
        Assert.Equal("content", child.Local);
        Assert.Same(SubtreeHide<Node>.Unset, grandchild.Local);
    }

    [Fact]
    public void Lifting_KeepsAHideTheDescendantDeclaredWhileExcluded()
    {
        // M1: the child declares its own hidden state (AccessibilityHidden) while its ancestor is excluded.
        var (hide, root, child, _) = Tree();
        hide.Exclude(root);
        hide.Claim(child);
        child.Local = "raw";
        hide.Lift(root);
        Assert.True(child.Raw, "the child's own declaration survives the ancestor's lift");
    }

    [Fact]
    public void Lifting_TheOuterExclusion_KeepsAStillExcludedInnerSubtreeHidden()
    {
        var (hide, root, child, grandchild) = Tree();
        hide.Exclude(root);
        hide.Claim(child);
        hide.Exclude(child);
        hide.Lift(root);
        Assert.True(child.Raw, "the inner root's own exclusion");
        Assert.True(grandchild.Raw, "the inner root's subtree stays hidden");
        // The inner record took the grandchild over: lifting it restores the original value.
        hide.Lift(child);
        Assert.Same(SubtreeHide<Node>.Unset, grandchild.Local);
    }

    [Fact]
    public void Lifting_TheInnerExclusion_UnderAStillExcludedOuter_KeepsItsSubtreeHidden()
    {
        var (hide, root, child, grandchild) = Tree();
        hide.Exclude(child);
        hide.Exclude(root);
        hide.Lift(child);
        Assert.True(grandchild.Raw, "the outer root still excludes it");
        hide.Lift(root);
        Assert.Same(SubtreeHide<Node>.Unset, grandchild.Local);
    }

    [Fact]
    public void ADescendantClaimedThenHiddenAgain_IsRestoredToItsValueAtTheRehide_NotTheFirstHides()
    {
        // R3: the claim left the first entry (prior "control") in the record, the re-hide added a second for the same
        // owner, and the lift restored the stale first one.
        var (hide, root, child, _) = Tree();
        child.Local = "control";
        hide.Exclude(root);
        Assert.True(child.Raw);

        hide.Claim(child);
        child.Local = "content"; // the child's own declaration
        hide.Rehide(root);
        Assert.True(child.Raw, "hidden again under the exclusion");

        Assert.True(hide.Lift(root));
        Assert.Equal("content", child.Local);
    }

    [Fact]
    public void Rehide_HidesDescendantsAddedLater_AndLiftRestoresThem()
    {
        var (hide, root, child, _) = Tree();
        hide.Exclude(root);
        var late = child.Add(new Node("late") { Local = "content" });
        Assert.False(late.Raw);
        hide.Rehide(root);
        Assert.True(late.Raw);
        hide.Lift(root);
        Assert.Equal("content", late.Local);
    }

    [Fact]
    public void HideAll_HidesTheRootAndItsSubtree_RecordingNothing()
    {
        var (hide, root, child, grandchild) = Tree();
        hide.HideAll(root);
        Assert.True(root.Raw && child.Raw && grandchild.Raw);
        Assert.False(hide.Lift(root));
    }
}
