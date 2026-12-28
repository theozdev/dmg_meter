using System.IO.Compression;
using System.Text.Json;
using Microsoft.Data.Sqlite;

if (args.Length != 2)
{
    Console.Error.WriteLine("Usage: BuildSourceCatalog <EVE-O SDE sqlite file> <output json>");
    return 2;
}

try
{
    using var database = new SqliteConnection(new SqliteConnectionStringBuilder
    {
        DataSource = Path.GetFullPath(args[0]), Mode = SqliteOpenMode.ReadOnly
    }.ToString());
    database.Open();
    using var manifest = database.CreateCommand();
    manifest.CommandText = "SELECT build FROM manifest WHERE schema=2";
    int build = Convert.ToInt32(manifest.ExecuteScalar() ?? throw new InvalidDataException("Unsupported static-data catalog schema."));

    IEnumerable<(string Key, JsonDocument Record)> ReadRecords(string dataset)
    {
        using var command = database.CreateCommand();
        command.CommandText = "SELECT r.key,r.block,r.offset,r.length,b.data FROM records r JOIN blocks b ON b.id=r.block WHERE r.dataset=$dataset ORDER BY r.block";
        command.Parameters.AddWithValue("$dataset", dataset);
        using var reader = command.ExecuteReader();
        long previous = -1;
        byte[] block = [];
        while (reader.Read())
        {
            long id = reader.GetInt64(1);
            if (id != previous)
            {
                using var input = new MemoryStream((byte[])reader[4]);
                using var decompressor = new BrotliStream(input, CompressionMode.Decompress);
                using var output = new MemoryStream();
                decompressor.CopyTo(output);
                block = output.ToArray();
                previous = id;
            }
            yield return (reader.GetString(0), JsonDocument.Parse(block.AsMemory(reader.GetInt32(2), reader.GetInt32(3))));
        }
    }

    var groups = new Dictionary<int, int>();
    foreach (var (key, record) in ReadRecords("groups"))
    using (record)
        if (record.RootElement.TryGetProperty("categoryID", out var category)) groups[int.Parse(key)] = category.GetInt32();

    // Bits: drone=1, fighter=2, safe outgoing-only collision=4, unsafe collision=8.
    var candidates = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    for (int pass = 0; pass < 2; pass++)
    {
        foreach (var (_, record) in ReadRecords("types"))
        using (record)
        {
            var root = record.RootElement;
            if (!root.TryGetProperty("groupID", out var group) || !root.TryGetProperty("name", out var names) || names.ValueKind != JsonValueKind.Object)
                continue;
            int category = groups.GetValueOrDefault(group.GetInt32());
            int flag = category == 18 ? 1 : category == 87 ? 2 : 4;
            if ((pass == 0) != (flag != 4)) continue;
            foreach (var name in names.EnumerateObject())
            {
                if (name.Value.ValueKind != JsonValueKind.String) continue;
                string text = (name.Value.GetString() ?? "").Trim();
                if (text.Length == 0 || text.Any(char.IsControl)) continue;
                if (pass == 0) candidates[text] = candidates.GetValueOrDefault(text) | flag;
                else if (candidates.TryGetValue(text, out int existing))
                    // Blueprint and NPC-only names cannot be the player's outgoing source.
                    candidates[text] = existing | flag | (category is 9 or 11 ? 0 : 8);
            }
        }
    }

    string[] Names(int flags) => candidates.Where(item => item.Value == flags).Select(item => item.Key)
        .Order(StringComparer.OrdinalIgnoreCase).ToArray();
    var catalog = new
    {
        Source = "EVE Online Static Data Export (CCP Games)",
        Build = build,
        Drones = Names(1),
        Fighters = Names(2),
        OutgoingOnlyDrones = Names(5),
        OutgoingOnlyFighters = Names(6)
    };
    if (catalog.Drones.Length == 0) throw new InvalidDataException("The static-data catalog contains no drone names.");
    string destination = Path.GetFullPath(args[1]);
    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
    string temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
    try
    {
        File.WriteAllText(temporary, JsonSerializer.Serialize(catalog, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporary, destination, overwrite: true);
    }
    finally { if (File.Exists(temporary)) File.Delete(temporary); }
    Console.WriteLine($"Build {build}: {catalog.Drones.Length + catalog.OutgoingOnlyDrones.Length} drone names; " +
                      $"{catalog.Fighters.Length + catalog.OutgoingOnlyFighters.Length} fighter names.");
    return 0;
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SqliteException or JsonException or
                           InvalidDataException or FormatException or InvalidOperationException or ArgumentException)
{
    Console.Error.WriteLine($"Could not build source catalog: {ex.Message}");
    return 1;
}
