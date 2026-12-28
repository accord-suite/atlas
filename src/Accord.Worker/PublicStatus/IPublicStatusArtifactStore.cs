namespace Accord.Worker.PublicStatus;

public interface IPublicStatusArtifactStore
{
    Task WriteAsync(PublicStatusArtifact artifact, CancellationToken cancellationToken);
}
