namespace Microsoft.UI.Reactor.Maui;

/// <summary>
/// Wraps one key of several chained mappers (spec 071 §4.12.3 deviation 1): a view mapper and the concrete mappers that
/// chain to it each get the wrap, because a concrete mapper caches what it resolved; a mapping pass that runs through two
/// of them runs the wrap once, the inner one only passing through.
/// </summary>
internal static class MapperWraps
{
    // The (handler, key) pairs whose wrap is running on this thread: a nested pass for another handler runs its own.
    [ThreadStatic] private static List<(IElementHandler Handler, string Key)>? t_running;

    internal static void Install(IEnumerable<IPropertyMapper> mappers, string key, Action<IViewHandler, IView, Action<IElementHandler, IElement>?> around)
    {
        foreach (var mapper in mappers)
            ((IPropertyMapper<IElement, IElementHandler>)mapper).ModifyMapping<IView, IViewHandler>(key, (handler, view, previous) =>
            {
                var running = t_running ??= [];
                foreach (var (h, k) in running)
                {
                    if (ReferenceEquals(h, handler) && k == key)
                    {
                        previous?.Invoke(handler, view);
                        return;
                    }
                }
                running.Add((handler, key));
                try
                {
                    around(handler, view, previous);
                }
                finally
                {
                    running.RemoveAt(running.Count - 1);
                }
            });
    }
}
