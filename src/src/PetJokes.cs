using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace TonyDuty;

internal sealed record PetJoke(string Id, string Text);

/// <summary>Reads the supplied joke catalogue without depending on game or UI assemblies.</summary>
internal static class PetJokes
{
    private const string ResourceName = "TonyDuty.DefectJokes.zhs.json";
    private const int MaxResourceBytes = 256 * 1024;
    internal const int MaxJokeCount = 512;
    private const int MaxIdLength = 128;
    private const int MaxTextLength = 16 * 1024;

    internal static IReadOnlyList<PetJoke> Load()
    {
        using Stream stream = typeof(PetJokes).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidDataException($"Missing joke catalogue: {ResourceName}");
        // Keep parsing bounded even when this file is compiled into a standalone host.
        byte[] bytes = new byte[MaxResourceBytes + 1];
        int length = 0;
        while (length < bytes.Length)
        {
            int read = stream.Read(bytes, length, bytes.Length - length);
            if (read == 0) break;
            length += read;
        }
        if (length == 0 || length > MaxResourceBytes)
            throw new InvalidDataException("Joke catalogue is empty or exceeds its size limit.");

        try
        {
            using JsonDocument document = JsonDocument.Parse(bytes.AsMemory(0, length),
                new JsonDocumentOptions { MaxDepth = 8 });
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("jokes", out JsonElement entries)
                || entries.ValueKind != JsonValueKind.Array
                || entries.GetArrayLength() is < 1 or > MaxJokeCount)
                throw new InvalidDataException("Joke catalogue must contain a nonempty, bounded jokes array.");

            var jokes = new List<PetJoke>(entries.GetArrayLength());
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonElement entry in entries.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object
                    || !entry.TryGetProperty("id", out JsonElement id)
                    || id.ValueKind != JsonValueKind.String
                    || !entry.TryGetProperty("text", out JsonElement text)
                    || text.ValueKind != JsonValueKind.String)
                    throw new InvalidDataException("Every joke must contain a string id and text.");
                var joke = new PetJoke(id.GetString()!, text.GetString()!);
                Validate(joke, ids);
                jokes.Add(joke);
            }
            // Preserve original wording and prevent callers from modifying the catalogue.
            return jokes.AsReadOnly();
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("Joke catalogue is not valid JSON.", error);
        }
    }

    internal static void Validate(PetJoke? joke, HashSet<string> ids)
    {
        if (joke is null || string.IsNullOrWhiteSpace(joke.Id)
            || joke.Id.Length > MaxIdLength || string.IsNullOrWhiteSpace(joke.Text)
            || joke.Text.Length > MaxTextLength)
            throw new InvalidDataException("Joke id and text must be nonempty and within their length limits.");
        if (!ids.Add(joke.Id))
            throw new InvalidDataException($"Duplicate joke id: {joke.Id}");
    }
}

/// <summary>A cosmetic shuffle bag; each joke appears once before the next round.</summary>
internal sealed class PetJokeDeck
{
    private readonly PetJoke[] _jokes;
    private readonly int[] _order;
    private readonly Random _random;
    private int _cursor;
    private int _previous = -1;

    internal PetJokeDeck(IReadOnlyList<PetJoke> jokes, Random? random = null)
    {
        ArgumentNullException.ThrowIfNull(jokes);
        if (jokes.Count is < 1 or > PetJokes.MaxJokeCount)
            throw new ArgumentException("The joke deck must contain a nonempty, bounded catalogue.", nameof(jokes));
        _jokes = new PetJoke[jokes.Count];
        _order = new int[jokes.Count];
        var ids = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < jokes.Count; i++)
        {
            PetJoke joke = jokes[i];
            PetJokes.Validate(joke, ids);
            _jokes[i] = joke;
            _order[i] = i;
        }
        _random = random ?? Random.Shared;
        _cursor = _order.Length;
    }

    internal PetJoke Next()
    {
        if (_cursor == _order.Length) Shuffle();
        _previous = _order[_cursor++];
        return _jokes[_previous];
    }

    private void Shuffle()
    {
        for (int i = _order.Length - 1; i > 0; i--)
        {
            int swap = _random.Next(i + 1);
            (_order[i], _order[swap]) = (_order[swap], _order[i]);
        }
        if (_order.Length > 1 && _order[0] == _previous)
        {
            int swap = _random.Next(1, _order.Length);
            (_order[0], _order[swap]) = (_order[swap], _order[0]);
        }
        _cursor = 0;
    }
}
