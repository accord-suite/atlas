using System.Text;
using Accord.Api.Core.Services;

namespace Accord.Worker.PublicStatus;

public sealed class AtomicFilePublicStatusArtifactStore(PublicStatusOutputOptions options)
    : IPublicStatusArtifactStore
{
    public async Task WriteAsync(PublicStatusArtifact artifact, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(options.OutputDirectory);
        var destination = Path.Combine(options.OutputDirectory, "index.html");
        var temporary = Path.Combine(options.OutputDirectory, $".index-{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write,
                             FileShare.None, 16 * 1024, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                var bytes = Encoding.UTF8.GetBytes(artifact.Html);
                await stream.WriteAsync(bytes, cancellationToken);
                await stream.FlushAsync(cancellationToken);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporary, destination, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }
}
