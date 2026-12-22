using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Amazon.S3.Util;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Infra.External;

public sealed class MinioFileStorage : IFileStorage, IDisposable
{
    private readonly string _bucketName;
    private readonly string _serviceUrl;
    private readonly string _accessKey;
    private readonly string _secretKey;
    private readonly SemaphoreSlim _bucketLock = new(1, 1);
    private readonly object _clientLock = new();

    private AmazonS3Client? _client;
    private volatile bool _bucketEnsured;

    public MinioFileStorage(IConfiguration configuration, IHostEnvironment? environment = null)
    {
        var endpoint = configuration["Minio:Endpoint"] ?? "localhost:9000";
        var useSsl = bool.TryParse(configuration["Minio:UseSsl"], out var parsedSsl) && parsedSsl;
        var isDevOrTesting = environment is null || environment.IsDevelopment() || environment.IsEnvironment("Testing");

        var rawAccessKey = configuration["Minio:AccessKey"];
        var rawSecretKey = configuration["Minio:SecretKey"];

        _serviceUrl = NormalizeServiceUrl(endpoint, useSsl);
        _accessKey = IsPlaceholderOrEmpty(rawAccessKey)
            ? (isDevOrTesting ? "minioadmin" : string.Empty)
            : rawAccessKey!.Trim();
        _secretKey = IsPlaceholderOrEmpty(rawSecretKey)
            ? (isDevOrTesting ? "minioadmin123" : string.Empty)
            : rawSecretKey!.Trim();
        _bucketName = string.IsNullOrWhiteSpace(configuration["Minio:Bucket"])
            ? "smart-fitness"
            : configuration["Minio:Bucket"]!.Trim();
    }

    private static bool IsPlaceholderOrEmpty(string? value) =>
        string.IsNullOrWhiteSpace(value) ||
        string.Equals(value.Trim(), "CHANGE_ME", StringComparison.OrdinalIgnoreCase);

    public async Task<string> UploadAsync(
        string objectKey,
        Stream content,
        string contentType,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(objectKey);
        ArgumentNullException.ThrowIfNull(content);

        var normalizedKey = objectKey.TrimStart('/');
        var client = GetClient();

        await EnsureBucketExistsAsync(client, ct);

        var putRequest = new PutObjectRequest
        {
            BucketName = _bucketName,
            Key = normalizedKey,
            InputStream = content,
            ContentType = string.IsNullOrWhiteSpace(contentType)
                ? "application/octet-stream"
                : contentType
        };

        await client.PutObjectAsync(putRequest, ct);
        return normalizedKey;
    }

    public async Task<string> GetUrlAsync(
        string objectKey,
        TimeSpan? expiry = null,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(objectKey);

        var normalizedKey = objectKey.TrimStart('/');
        var client = GetClient();
        var effectiveExpiry = expiry ?? TimeSpan.FromHours(1);

        var request = new GetPreSignedUrlRequest
        {
            BucketName = _bucketName,
            Key = normalizedKey,
            Verb = HttpVerb.GET,
            Expires = DateTime.UtcNow.Add(effectiveExpiry)
        };

        return await client.GetPreSignedURLAsync(request);
    }

    public async Task DeleteAsync(string objectKey, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(objectKey);

        var normalizedKey = objectKey.TrimStart('/');
        var client = GetClient();

        var request = new DeleteObjectRequest
        {
            BucketName = _bucketName,
            Key = normalizedKey
        };

        await client.DeleteObjectAsync(request, ct);
    }

    public void Dispose()
    {
        _bucketLock.Dispose();
        _client?.Dispose();
    }

    private AmazonS3Client GetClient()
    {
        if (_client is not null)
        {
            return _client;
        }

        lock (_clientLock)
        {
            if (_client is null)
            {
                var config = new AmazonS3Config
                {
                    ServiceURL = _serviceUrl,
                    ForcePathStyle = true
                };

                var credentials = new BasicAWSCredentials(_accessKey, _secretKey);
                _client = new AmazonS3Client(credentials, config);
            }

            return _client;
        }
    }

    private async Task EnsureBucketExistsAsync(AmazonS3Client client, CancellationToken ct)
    {
        if (_bucketEnsured)
        {
            return;
        }

        await _bucketLock.WaitAsync(ct);
        try
        {
            if (_bucketEnsured)
            {
                return;
            }

            var exists = await AmazonS3Util.DoesS3BucketExistV2Async(client, _bucketName);
            if (!exists)
            {
                await client.PutBucketAsync(new PutBucketRequest
                {
                    BucketName = _bucketName
                }, ct);
            }

            _bucketEnsured = true;
        }
        finally
        {
            _bucketLock.Release();
        }
    }

    private static string NormalizeServiceUrl(string endpoint, bool useSsl)
    {
        var trimmed = endpoint.Trim().TrimEnd('/');
        if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return trimmed;
        }

        var scheme = useSsl ? "https" : "http";
        return $"{scheme}://{trimmed}";
    }
}
