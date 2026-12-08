namespace NoteNOW
{
    /// <summary>
    /// Remote catalogs may request auto-launch, but that behavior is opt-in for each run.
    /// </summary>
    internal static class NoteExecutionPolicy
    {
        public static bool AllowRemoteCatalogLaunch { get; set; }
    }
}