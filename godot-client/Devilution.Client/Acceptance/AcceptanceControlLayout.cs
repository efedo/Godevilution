namespace Devilution.Client.Acceptance;

/** Container sorting and focus scrolling can finish after a tab's first visible frame. */
internal static class AcceptanceControlLayout
{
    internal readonly record struct Bounds(double X, double Y, double Width, double Height)
    {
        internal bool Contains(Bounds child) => Width > 0 && Height > 0 && child.Width > 0 && child.Height > 0
            && child.X >= X - 0.5 && child.Y >= Y - 0.5
            && child.X + child.Width <= X + Width + 0.5 && child.Y + child.Height <= Y + Height + 0.5;
    }
    internal readonly record struct Observation(bool Visible, Bounds Control, Bounds Clip, Bounds Viewport, bool Enabled = true)
    {
        internal bool Ready => Visible && Enabled && Clip.Contains(Control) && Viewport.Contains(Control);
    }

    internal static async Task WaitAsync(Func<Observation> observe, Action reveal, Func<Task> nextFrame,
        Func<bool> expired, string context)
    {
        Observation? previous = null;
        while (true) {
            var current = observe();
            if (current.Ready && previous == current) return;
            if (expired()) throw new InvalidOperationException($"{context}: layout did not settle inside the viewport; {current}.");
            previous = current.Ready ? current : null;
            reveal();
            await nextFrame();
        }
    }

    /** Tab input must be observed on the requested page before its child controls can be used. */
    internal static async Task SelectPageAsync(Func<int> currentPage, int page, Func<Task> click,
        Func<Task> nextFrame, Func<bool> expired, string context)
    {
        var clicks = 0;
        int? previous = null;
        while (true) {
            var current = currentPage();
            if (current == page && previous == page) return;
            if (expired()) throw new InvalidOperationException($"{context}: the real tab control did not select {page}; current={current}; clicks={clicks}/3.");
            previous = current;
            if (current != page && clicks < 3) {
                clicks++;
                await click(); // Reselecting a tab is idempotent; never bypass its input handler.
            }
            await nextFrame();
        }
    }

    /** Restore the original page on completion, cancellation and failed input; never leave an inventory cursor behind. */
    internal static async Task OnPageAsync(Func<int> currentPage, Func<int, Task> selectPage, Func<Task> action, Action clearSelection)
    {
        var original = currentPage();
        try { await action(); }
        finally {
            clearSelection();
            if (currentPage() != original) await selectPage(original);
        }
    }
}
