namespace SmartFitness.Core.Interfaces;

public interface IFileStorage
{
    Task<string> UploadAsync(
        string objectKey,
        Stream content,
        string contentType,
        CancellationToken ct = default);

    Task<string> GetUrlAsync(
        string objectKey,
        TimeSpan? expiry = null,
        CancellationToken ct = default);

    Task DeleteAsync(
        string objectKey,
        CancellationToken ct = default);
}
