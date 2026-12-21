using System.Text.Json;

namespace ItemRoulette;

/// <summary>One line of JSON per spin, so a disputed result in a tournament can be looked up.</summary>
public sealed class SpinLog(string? folder)
{
    private static readonly JsonSerializerOptions Json = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private bool _failed;

    public string? Folder => folder;

    public void Write(object entry)
    {
        if (folder == null || _failed) return;
        try
        {
            Directory.CreateDirectory(folder);
            File.AppendAllText(Path.Combine(folder, $"roulette-{DateTime.UtcNow:yyyy-MM-dd}.jsonl"), JsonSerializer.Serialize(entry, Json) + "\n");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _failed = true; // say so once; a full disk must not stop the match
            Console.WriteLine($"[Roulette] spins are not being logged: {e.Message}");
        }
    }
}
