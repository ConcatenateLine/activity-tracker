namespace ActivityTracker.UI.Resume
{
    /// <summary>
    /// Stand-in tab content for slices not yet implemented (Notes, Log,
    /// Projects). No search/pager chrome — just the centered empty state.
    /// </summary>
    internal sealed class PlaceholderSurface : ResumeSurface
    {
        public PlaceholderSurface(string tabName)
            : base(chrome: false)
        {
            ShowEmpty(
                $"{tabName} is coming soon.",
                "This section is being built — check back in a later update.");
        }
    }
}
