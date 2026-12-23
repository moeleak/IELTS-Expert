namespace IELTSExpert.Core;

public static class LibraryContents
{
    extension(LibraryContent content)
    {
        /// <summary>A picture or a sound.</summary>
        /// <exception cref="PackException">It is missing or damaged, or can't be downloaded.</exception>
        /// <exception cref="OperationCanceledException">It was stopped, or the pack was closed in the meantime.</exception>
        public Task<byte[]> DataAsync(string path, CancellationToken cancellation = default) => Cancelling.RunAsync(stop => content.Data(path, stop), cancellation);
    }
}
