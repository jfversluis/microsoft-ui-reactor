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
    // ── #30 MF2: a subtree that moves takes its hides with it only where an exclusion still covers it ──────────────────

    private static void Move(Node node, Node to)
    {
        node.Parent!.Children.Remove(node);
        to.Add(node);
    }

    [Fact]
    public void MF2_AMoveFromAnExcludedParentToAnIncludedOne_GivesTheHidesBack()
    {
        var (hide, root, child, grandchild) = Tree();
        child.Local = "content";
        var elsewhere = new Node("elsewhere");
        hide.Exclude(root);
        Assert.True(child.Raw && grandchild.Raw); // the premise: the exclusion hid them

        Move(child, elsewhere);
        hide.Reconcile(child);
        Assert.Equal("content", child.Local);
        Assert.Same(SubtreeHide<Node>.Unset, grandchild.Local);
        Assert.True(hide.IsExcluded(root)); // the former ancestor stays excluded; lifting it later touches nothing moved
        hide.Lift(root);
        Assert.Equal("content", child.Local);
    }

    [Fact]
    public void MF2_AMoveFromAnExcludedParentToAnExcludedOne_StaysHidden_AndTheDestinationsLiftRestoresIt()
    {
        var (hide, root, child, grandchild) = Tree();
        child.Local = "content";
        var destination = new Node("destination");
        destination.Add(new Node("resident"));
        hide.Exclude(root);
        hide.Exclude(destination);

        Move(child, destination);
        hide.Reconcile(child);
        Assert.True(child.Raw && grandchild.Raw);
        hide.Lift(root); // the former ancestor's lift no longer owns them
        Assert.True(child.Raw && grandchild.Raw);
        hide.Lift(destination); // the destination's does, with the values from before the first hide
        Assert.Equal("content", child.Local);
        Assert.Same(SubtreeHide<Node>.Unset, grandchild.Local);
    }

    [Fact]
    public void MF2_AMoveWithinTheExcludedRoot_KeepsItsHidesWithTheRoot()
    {
        var (hide, root, child, grandchild) = Tree();
        var sibling = root.Add(new Node("sibling"));
        hide.Exclude(root);
        Move(grandchild, sibling);
        hide.Reconcile(grandchild);
        Assert.True(grandchild.Raw);
        hide.Lift(root);
        Assert.Same(SubtreeHide<Node>.Unset, grandchild.Local);
    }
}
