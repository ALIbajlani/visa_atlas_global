using Microsoft.Data.Sqlite;
using VisaAtlas.Models;

namespace VisaAtlas.Services;

public class SavedSearch
{
    public int Id { get; set; }
    public string Label { get; set; } = string.Empty;
    public string? OriginCountry { get; set; }
    public string? DestCountry { get; set; }
    public VisaCategory? Category { get; set; }
    public DateTime CreatedAt { get; set; }

    public string OriginFlagPath => CountryFlags.ImagePath(OriginCountry);
    public string DestFlagPath => CountryFlags.ImagePath(DestCountry);
    public string OriginDisplay => OriginCountry ?? "Any";
    public string DestDisplay => DestCountry ?? "Any";
}

public class SavedSearchService
{
    private readonly DatabaseService _db;

    public SavedSearchService(DatabaseService db) { _db = db; }

    public async Task<int> AddAsync(SavedSearch s)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO SavedSearches (Label, OriginCountry, DestCountry, Category, CreatedAt)
            VALUES ($label, $o, $d, $c, $t);
            SELECT last_insert_rowid();
        """;
        cmd.Parameters.AddWithValue("$label", s.Label);
        cmd.Parameters.AddWithValue("$o", (object?)s.OriginCountry ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$d", (object?)s.DestCountry ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$c", s.Category.HasValue ? (object)(int)s.Category.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("$t", DateTime.UtcNow.ToString("o"));
        var id = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
        return (int)id;
    }

    public async Task<List<SavedSearch>> ListAsync()
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Id, Label, OriginCountry, DestCountry, Category, CreatedAt FROM SavedSearches ORDER BY CreatedAt DESC";
        var list = new List<SavedSearch>();
        using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            list.Add(new SavedSearch
            {
                Id = reader.GetInt32(0),
                Label = reader.GetString(1),
                OriginCountry = reader.IsDBNull(2) ? null : reader.GetString(2),
                DestCountry = reader.IsDBNull(3) ? null : reader.GetString(3),
                Category = reader.IsDBNull(4) ? null : (VisaCategory)reader.GetInt32(4),
                CreatedAt = DateTime.Parse(reader.GetString(5))
            });
        }
        return list;
    }

    public async Task DeleteAsync(int id)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM SavedSearches WHERE Id = $id";
        cmd.Parameters.AddWithValue("$id", id);
        await cmd.ExecuteNonQueryAsync();
    }
}
