using Azure.AI.OpenAI;
using Azure.Core;
using Azure.Storage.Blobs;
using Gatehouse.Standards;
using Npgsql;
using NpgsqlTypes;
using Pgvector;

namespace Gatehouse.Intake.Indexing;

/// <summary>HTTPS fetch of a public policy page. A non success status stops the run
/// naming the url, never indexes nothing silently.</summary>
public sealed class HttpDocumentSource(HttpClient client) : IDocumentSource
{
    public async Task<byte[]> FetchAsync(string url, CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync(url, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Fetch of {url} answered {(int)response.StatusCode}.");
        }
        return await response.Content.ReadAsByteArrayAsync(cancellationToken);
    }
}

/// <summary>The evidence copies: exact fetched bytes in the standards Blob container,
/// named by document, time, hash and language. The container is created on first use,
/// so no operator Bicep is needed for it.</summary>
public sealed class BlobRawStore(BlobServiceClient service) : IRawStore
{
    public const string ContainerName = "standards";

    public async Task SaveAsync(string documentName, string language, string contentHash, byte[] content, CancellationToken cancellationToken)
    {
        var container = service.GetBlobContainerClient(ContainerName);
        await container.CreateIfNotExistsAsync(cancellationToken: cancellationToken);
        var slug = string.Join('-', documentName.ToLowerInvariant().Split(' '));
        var name = $"{slug}/{DateTime.UtcNow:yyyyMMdd-HHmmss}-{contentHash[..8]}-{language}.html";
        await container.GetBlobClient(name).UploadAsync(new BinaryData(content), overwrite: false, cancellationToken);
    }
}

/// <summary>The Foundry embedding deployment, batched by the caller.</summary>
public sealed class AzureOpenAIEmbedder(AzureOpenAIClient client, string deployment) : IEmbedder
{
    public async Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken)
    {
        var embeddings = await client.GetEmbeddingClient(deployment)
            .GenerateEmbeddingsAsync(texts, cancellationToken: cancellationToken);
        return embeddings.Value.Select(e => e.ToFloats().ToArray()).ToArray();
    }
}

/// <summary>
/// The standards database over Npgsql. The access token is the password, fetched per
/// data source from the Postgres Entra audience. Draft writes are idempotent on the stable
/// id and touch drafts only, so a rerun writes nothing twice and history is never rewritten;
/// a publish replaces one document's published set in one transaction.
/// </summary>
public sealed class NpgsqlStandardsStore : IStandardsStore, IAsyncDisposable
{
    private const string Audience = "https://ossrdbms-aad.database.windows.net/.default";
    private readonly NpgsqlDataSource _dataSource;

    public NpgsqlStandardsStore(string host, string database, string user, TokenCredential credential)
    {
        var token = credential.GetToken(new TokenRequestContext([Audience]), CancellationToken.None);
        var builder = new NpgsqlDataSourceBuilder(
            $"Host={host};Database={database};Username={user};Password={token.Token};Ssl Mode=Require");
        builder.UseVector();
        _dataSource = builder.Build();
    }

    public async Task<string?> GetContentHashAsync(string documentName, CancellationToken cancellationToken)
    {
        await using var command = _dataSource.CreateCommand("SELECT content_hash FROM documents WHERE name = $1");
        command.Parameters.AddWithValue(documentName);
        return await command.ExecuteScalarAsync(cancellationToken) as string;
    }

    public async Task UpsertDocumentAsync(ManifestDocument document, string? contentHash, CancellationToken cancellationToken)
    {
        await using var command = _dataSource.CreateCommand(
            """
            INSERT INTO documents (name, title_en, title_fr, source_url, fetched_at, content_hash)
            VALUES ($1, $2, $3, $4, now(), $5)
            ON CONFLICT (name) DO UPDATE SET fetched_at = now(), content_hash = $5
            """);
        command.Parameters.AddWithValue(document.Name);
        command.Parameters.AddWithValue(document.Name);
        command.Parameters.Add(Text(document.TitleFr));
        command.Parameters.AddWithValue(document.Url);
        command.Parameters.Add(Text(contentHash));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<string, PublishedChunk>> PublishedChunksAsync(string documentName, CancellationToken cancellationToken)
    {
        var chunks = new Dictionary<string, PublishedChunk>(StringComparer.Ordinal);
        await using var command = _dataSource.CreateCommand(
            "SELECT id, body, role, attach_to FROM chunks WHERE document = $1 AND status = 'published'");
        command.Parameters.AddWithValue(documentName);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            chunks[reader.GetString(0)] = new PublishedChunk(
                reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.IsDBNull(3) ? Array.Empty<string>() : reader.GetFieldValue<string[]>(3));
        }
        return chunks;
    }

    /// <summary>The columns added after the first schema, each only when it is missing, so the
    /// indexer can run on a database made by an older db/standards-schema.sql. The statements are
    /// in that file too (StandardsSchema). A statement that changes a table needs the owner of the
    /// table, also when it would change nothing. So none is run on a table that has every column,
    /// and the identity of the indexer then needs to read and write rows and nothing more. When a
    /// column is missing and the identity may not change the table, this stops with the way out
    /// instead of a bare database error.</summary>
    public async Task EnsureSchemaAsync(CancellationToken cancellationToken)
    {
        var present = new List<string>();
        // Every role can read pg_attribute, whatever it may do with the table itself.
        await using (var columns = _dataSource.CreateCommand(
            "SELECT attname::text FROM pg_attribute " +
            "WHERE attrelid = to_regclass($1) AND attnum > 0 AND NOT attisdropped AND attname::text = ANY($2)"))
        {
            columns.Parameters.AddWithValue(StandardsSchema.Table);
            columns.Parameters.AddWithValue(StandardsSchema.Columns.ToArray());
            await using var reader = await columns.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                present.Add(reader.GetString(0));
            }
        }

        var statements = StandardsSchema.StatementsFor(present);
        if (statements.Count == 0)
        {
            return;
        }

        try
        {
            await using var command = _dataSource.CreateCommand(string.Join('\n', statements));
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        catch (PostgresException failure) when (failure.SqlState == PostgresErrorCodes.InsufficientPrivilege)
        {
            throw new InvalidOperationException(
                "The standards schema is behind this code and the indexer's identity may not change the tables. " +
                "An operator runs db/standards-schema.sql once as the owner of the tables (docs/standards.md), then the indexer again.",
                failure);
        }
    }

    public async Task<int> WriteDraftsAsync(IReadOnlyList<EmbeddedChunk> chunks, CancellationToken cancellationToken)
    {
        var written = 0;
        foreach (var embedded in chunks)
        {
            // A draft was never published, so it is refreshed in place; the WHERE keeps
            // published and retired rows exactly as they are.
            await using var command = _dataSource.CreateCommand(
                """
                INSERT INTO chunks (id, document, title, version, status, type, body, embedding, source_url, role, attach_to, kind, clause)
                VALUES ($1, $2, $3, $4, 'draft', $5, $6, $7, $8, $9, $10, $11, $12)
                ON CONFLICT (id) DO UPDATE
                    SET title = EXCLUDED.title, body = EXCLUDED.body,
                        embedding = EXCLUDED.embedding, source_url = EXCLUDED.source_url,
                        type = EXCLUDED.type, role = EXCLUDED.role, attach_to = EXCLUDED.attach_to,
                        kind = EXCLUDED.kind, clause = EXCLUDED.clause
                    WHERE chunks.status = 'draft'
                """);
            command.Parameters.AddWithValue(embedded.Chunk.Id);
            command.Parameters.AddWithValue(embedded.Chunk.Document);
            command.Parameters.AddWithValue(embedded.Chunk.Title);
            command.Parameters.AddWithValue(embedded.Chunk.Version);
            command.Parameters.AddWithValue(embedded.Chunk.Type ?? "standard");
            command.Parameters.AddWithValue(embedded.Chunk.Body);
            command.Parameters.AddWithValue(new Vector(embedded.Embedding));
            command.Parameters.AddWithValue(embedded.Chunk.SourceUrl);
            command.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Text, Value = (object?)embedded.Chunk.Role ?? DBNull.Value });
            command.Parameters.AddWithValue(embedded.Chunk.AttachTo.ToArray());
            command.Parameters.AddWithValue(embedded.Chunk.Kind);
            command.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Text, Value = (object?)embedded.Chunk.Clause ?? DBNull.Value });
            written += await command.ExecuteNonQueryAsync(cancellationToken);
        }
        return written;
    }

    public async Task<DocumentSetChange> ReplaceDocumentSetAsync(
        string documentName, IReadOnlyCollection<string> chunkIds, CancellationToken cancellationToken)
    {
        var ids = chunkIds.ToArray();
        await using var connection = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        await using var publish = new NpgsqlCommand(
            "UPDATE chunks SET status = 'published' WHERE document = $1 AND status = 'draft' AND id = ANY($2)",
            connection, transaction);
        publish.Parameters.AddWithValue(documentName);
        publish.Parameters.AddWithValue(ids);
        var published = await publish.ExecuteNonQueryAsync(cancellationToken);

        await using var retire = new NpgsqlCommand(
            "UPDATE chunks SET status = 'retired' WHERE document = $1 AND status = 'published' AND NOT (id = ANY($2))",
            connection, transaction);
        retire.Parameters.AddWithValue(documentName);
        retire.Parameters.AddWithValue(ids);
        var retired = await retire.ExecuteNonQueryAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return new DocumentSetChange(published, retired);
    }

    public async Task<IReadOnlyList<(string, int)>> PublishedPairsAsync(CancellationToken cancellationToken)
    {
        var pairs = new List<(string, int)>();
        await using var command = _dataSource.CreateCommand("SELECT id, version FROM chunks WHERE status = 'published' ORDER BY id");
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            pairs.Add((reader.GetString(0), reader.GetInt32(1)));
        }
        return pairs;
    }

    public async Task<IReadOnlyList<(string, int)>> RetiredPairsAsync(string documentName, CancellationToken cancellationToken)
    {
        var pairs = new List<(string, int)>();
        await using var command = _dataSource.CreateCommand(
            "SELECT id, version FROM chunks WHERE document = $1 AND status = 'retired' ORDER BY id");
        command.Parameters.AddWithValue(documentName);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            pairs.Add((reader.GetString(0), reader.GetInt32(1)));
        }
        return pairs;
    }

    public async Task SaveSnapshotAsync(string snapshotId, IReadOnlyList<(string, int)> pairs, string note, CancellationToken cancellationToken)
    {
        await using var insert = _dataSource.CreateCommand(
            "INSERT INTO snapshots (id, note) VALUES ($1, $2) ON CONFLICT (id) DO NOTHING");
        insert.Parameters.AddWithValue(snapshotId);
        insert.Parameters.AddWithValue(note);
        await insert.ExecuteNonQueryAsync(cancellationToken);

        foreach (var (chunkId, _) in pairs)
        {
            await using var link = _dataSource.CreateCommand(
                "INSERT INTO snapshot_chunks (snapshot_id, chunk_id) VALUES ($1, $2) ON CONFLICT DO NOTHING");
            link.Parameters.AddWithValue(snapshotId);
            link.Parameters.AddWithValue(chunkId);
            await link.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    /// <summary>A text parameter that may be null; typed, so Postgres never has to guess.</summary>
    private static NpgsqlParameter Text(string? value) =>
        new() { NpgsqlDbType = NpgsqlDbType.Text, Value = (object?)value ?? DBNull.Value };

    public ValueTask DisposeAsync() => _dataSource.DisposeAsync();
}
