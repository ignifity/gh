// Stand ins for the client libraries that come from nuget, only so the repository's own code
// compiles in a workspace that cannot reach nuget. Nothing here does anything: the tests use
// the fakes of tests/Gatehouse.Hub.Tests/Fakes.cs, never these types. Each stand in holds only
// the members the repository's code calls. CI builds against the real libraries.
#pragma warning disable CS9113 // a parameter that is never read
namespace System
{
    public sealed class BinaryData(ReadOnlyMemory<byte> bytes)
    {
        public static BinaryData FromString(string text) => new(System.Text.Encoding.UTF8.GetBytes(text));
        public static BinaryData FromBytes(byte[] data) => new(data);
        public ReadOnlyMemory<byte> ToMemory() => bytes;
        public byte[] ToArray() => bytes.ToArray();
        public System.IO.Stream ToStream() => new System.IO.MemoryStream(bytes.ToArray());
        public override string ToString() => System.Text.Encoding.UTF8.GetString(bytes.Span);
    }
}

namespace System.ClientModel
{
    public class ClientResult<T>(T value) { public T Value { get; } = value; }
    public class ClientResultException : Exception
    {
        private readonly Primitives.PipelineResponse? _response;

        public ClientResultException(string message, Primitives.PipelineResponse? response = null) : base(message)
        {
            _response = response;
            Status = response?.Status ?? 0;
        }

        // As in the library: 0 when no response came, and a class that inherits may set it
        // (Microsoft Learn, ClientResultException.Status, read 18 Nov 2026). A test makes the
        // error of a deployment that is gone that way.
        public int Status { get; protected set; }
        public Primitives.PipelineResponse? GetRawResponse() => _response;
    }
}

namespace System.ClientModel.Primitives
{
    public abstract class PipelineResponseHeaders
    {
        public abstract bool TryGetValue(string name, out string? value);
    }

    public abstract class PipelineResponse
    {
        public abstract int Status { get; }
        public abstract BinaryData Content { get; }
        public abstract PipelineResponseHeaders Headers { get; }
    }
}

namespace Azure
{
    public readonly struct ETag(string value)
    {
        public static readonly ETag All = new("*");
        public override string ToString() => value;
    }

    public class RequestFailedException(int status, string message = "") : Exception(message)
    {
        public int Status { get; } = status;
    }

    public class Response<T>(T value) { public T Value { get; } = value; }
}

namespace Azure.Core
{
    public readonly struct AccessToken(string token, DateTimeOffset expiresOn)
    {
        public string Token { get; } = token;
        public DateTimeOffset ExpiresOn { get; } = expiresOn;
    }

    public readonly struct TokenRequestContext(string[] scopes) { public string[] Scopes { get; } = scopes; }

    public abstract class TokenCredential
    {
        public abstract ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken);
        public abstract AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken);
    }
}

namespace Azure.Storage.Blobs.Models
{
    public sealed class BlobRequestConditions { public Azure.ETag? IfNoneMatch { get; set; } }
    public sealed class BlobUploadOptions { public BlobRequestConditions? Conditions { get; set; } }
    public sealed class BlobDownloadResult { public BinaryData Content { get; init; } = BinaryData.FromString(""); }
    public sealed class BlobContentInfo;
}

namespace Azure.Storage.Blobs
{
    using Azure.Storage.Blobs.Models;

    public class BlobClient
    {
        public Uri Uri => new("https://stub.invalid/");
        public Task<Azure.Response<BlobContentInfo>> UploadAsync(BinaryData content, BlobUploadOptions options, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
        public Task<Azure.Response<BlobDownloadResult>> DownloadContentAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
        public Task<Azure.Response<bool>> ExistsAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    public class BlobContainerClient
    {
        public Uri Uri => new("https://stub.invalid/");
        public BlobClient GetBlobClient(string blobName) => new();
    }

    public class BlobServiceClient
    {
        public BlobContainerClient GetBlobContainerClient(string blobContainerName) => new();
    }
}

namespace Microsoft.Azure.Cosmos
{
    public readonly struct PartitionKey
    {
        public PartitionKey(string value) { }
        public PartitionKey(double value) { }
        public PartitionKey(bool value) { }
    }

    public class ItemRequestOptions
    {
        public bool? EnableContentResponseOnWrite { get; set; }
        public string? IfMatchEtag { get; set; }
    }

    public class ItemResponse<T>
    {
        public T Resource { get; init; } = default!;
        public string ETag { get; init; } = "";
    }

    public class CosmosException(System.Net.HttpStatusCode statusCode, string message = "") : Exception(message)
    {
        public System.Net.HttpStatusCode StatusCode { get; } = statusCode;
    }

    public class QueryDefinition(string query)
    {
        public string QueryText { get; } = query;
        public QueryDefinition WithParameter(string name, object value) => this;
    }

    public class QueryRequestOptions
    {
        public PartitionKey? PartitionKey { get; set; }
    }

    public abstract class FeedResponse<T> : IEnumerable<T>
    {
        public abstract IEnumerator<T> GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    public abstract class FeedIterator<T> : IDisposable
    {
        public abstract bool HasMoreResults { get; }
        public abstract Task<FeedResponse<T>> ReadNextAsync(CancellationToken cancellationToken = default);
        public void Dispose() { }
    }

    public abstract class Container
    {
        public abstract FeedIterator<T> GetItemQueryIterator<T>(
            QueryDefinition queryDefinition, string? continuationToken = null, QueryRequestOptions? requestOptions = null);
        public abstract Task<ItemResponse<T>> CreateItemAsync<T>(
            T item, PartitionKey? partitionKey = null, ItemRequestOptions? requestOptions = null, CancellationToken cancellationToken = default);
        public abstract Task<ItemResponse<T>> ReadItemAsync<T>(
            string id, PartitionKey partitionKey, ItemRequestOptions? requestOptions = null, CancellationToken cancellationToken = default);
        public abstract Task<ItemResponse<T>> ReplaceItemAsync<T>(
            T item, string id, PartitionKey? partitionKey = null, ItemRequestOptions? requestOptions = null, CancellationToken cancellationToken = default);
        public abstract Task<ItemResponse<T>> UpsertItemAsync<T>(
            T item, PartitionKey? partitionKey = null, ItemRequestOptions? requestOptions = null, CancellationToken cancellationToken = default);
        public abstract Task<ItemResponse<T>> DeleteItemAsync<T>(
            string id, PartitionKey partitionKey, ItemRequestOptions? requestOptions = null, CancellationToken cancellationToken = default);
    }
}

namespace OpenAI.Chat
{
    using System.ClientModel;

    public abstract class ChatMessage;
    public sealed class SystemChatMessage(string content) : ChatMessage;
    public sealed class UserChatMessage(string content) : ChatMessage;

    public sealed class ChatResponseFormat
    {
        public static ChatResponseFormat CreateJsonSchemaFormat(
            string jsonSchemaFormatName, BinaryData jsonSchema, string? jsonSchemaFormatDescription = null, bool? jsonSchemaIsStrict = null) => new();
    }

    public readonly struct ChatReasoningEffortLevel(string value) { public override string ToString() => value; }

    public sealed class ChatCompletionOptions
    {
        public ChatResponseFormat? ResponseFormat { get; set; }
        public ChatReasoningEffortLevel? ReasoningEffortLevel { get; set; }
    }

    public sealed class ChatMessageContentPart { public string Text { get; init; } = ""; }
    public sealed class ChatOutputTokenUsageDetails { public int ReasoningTokenCount { get; init; } }

    public sealed class ChatTokenUsage
    {
        public int InputTokenCount { get; init; }
        public int OutputTokenCount { get; init; }
        public ChatOutputTokenUsageDetails? OutputTokenDetails { get; init; }
    }

    public sealed class ChatCompletion
    {
        public IReadOnlyList<ChatMessageContentPart> Content { get; init; } = [];
        public string? Refusal { get; init; }
        public ChatTokenUsage? Usage { get; init; }
    }

    public class ChatClient
    {
        public Task<ClientResult<ChatCompletion>> CompleteChatAsync(
            IEnumerable<ChatMessage> messages, ChatCompletionOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}

namespace Azure.AI.OpenAI
{
    public class AzureOpenAIClient
    {
        public global::OpenAI.Chat.ChatClient GetChatClient(string deploymentName) => new();
    }
}

namespace Npgsql
{
    public sealed class NpgsqlParameterCollection
    {
        public void AddWithValue(object value) { }
        public void AddWithValue(string parameterName, object value) { }
    }

    public sealed class NpgsqlDataReader : IAsyncDisposable
    {
        public Task<bool> ReadAsync(CancellationToken cancellationToken = default) => Task.FromResult(false);
        public string GetString(int ordinal) => throw new NotSupportedException();
        public int GetInt32(int ordinal) => throw new NotSupportedException();
        public bool IsDBNull(int ordinal) => throw new NotSupportedException();
        public T GetFieldValue<T>(int ordinal) => throw new NotSupportedException();
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    public sealed class NpgsqlCommand : IAsyncDisposable
    {
        public NpgsqlParameterCollection Parameters { get; } = new();
        public Task<object?> ExecuteScalarAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<int> ExecuteNonQueryAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<NpgsqlDataReader> ExecuteReaderAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    public sealed class NpgsqlDataSource : IAsyncDisposable
    {
        public NpgsqlCommand CreateCommand(string? commandText = null) => new();
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    public sealed class NpgsqlDataSourceBuilder(string connectionString)
    {
        public NpgsqlDataSource Build() => new();
    }
}
