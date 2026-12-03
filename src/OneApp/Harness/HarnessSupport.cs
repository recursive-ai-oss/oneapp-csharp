using System.Buffers;
using System.Text.Json;

namespace OneApp.Harness;

/// <summary>An error a verb reports to the caller: a stable <see cref="Code"/> and a message that says what was expected.</summary>
internal sealed class HarnessException : Exception
{
    public HarnessException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    public string Code { get; }

    public static HarnessException Invalid(string message) => new("invalid_argument", message);
}

/// <summary>What a verb returns: JSON text, and for a capture the PNG that goes beside it.</summary>
internal readonly record struct VerbResult(string Json, byte[]? Png = null);

/// <summary>Builds a verb's JSON result with <see cref="Utf8JsonWriter"/>, so no reflection or serializer metadata is involved.</summary>
internal sealed class JsonOut : IDisposable
{
    private readonly ArrayBufferWriter<byte> _buffer = new();

    public JsonOut()
    {
        Writer = new Utf8JsonWriter(_buffer);
    }

    public Utf8JsonWriter Writer { get; }

    public string Finish()
    {
        Writer.Flush();
        return System.Text.Encoding.UTF8.GetString(_buffer.WrittenSpan);
    }

    public void Dispose() => Writer.Dispose();
}

/// <summary>A verb's arguments: typed reads that name what was expected, and a check that nothing unknown was passed.</summary>
internal sealed class HarnessArgs
{
    private readonly JsonElement _args;
    private readonly string _verb;

    public HarnessArgs(string verb, JsonElement args, HashSet<string> allowed)
    {
        _verb = verb;
        _args = args;
        if (args.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in args.EnumerateObject())
            {
                if (!allowed.Contains(p.Name))
                {
                    throw HarnessException.Invalid($"'{verb}' has no argument '{p.Name}'. Arguments: {string.Join(", ", allowed.Order(StringComparer.Ordinal))}.");
                }
            }
        }
        else if (args.ValueKind != JsonValueKind.Undefined && args.ValueKind != JsonValueKind.Null)
        {
            throw HarnessException.Invalid($"'{verb}' takes a JSON object of arguments.");
        }
    }

    private bool TryGet(string name, out JsonElement value)
    {
        value = default;
        if (_args.ValueKind != JsonValueKind.Object || !_args.TryGetProperty(name, out value) || value.ValueKind == JsonValueKind.Null)
        {
            return false;
        }

        return true;
    }

    public string? String(string name)
    {
        if (!TryGet(name, out var v))
        {
            return null;
        }

        if (v.ValueKind != JsonValueKind.String)
        {
            throw HarnessException.Invalid($"'{_verb}': '{name}' must be a string.");
        }

        return v.GetString();
    }

    /// <summary>The optional <c>window</c> argument, which may be a string (<c>main</c>, <c>focused</c>) or a window id number.</summary>
    public string? WindowName()
    {
        if (!TryGet("window", out var v))
        {
            return null;
        }

        return v.ValueKind switch
        {
            JsonValueKind.String => v.GetString(),
            JsonValueKind.Number when v.TryGetInt32(out var id) && id >= 0 => id.ToString(System.Globalization.CultureInfo.InvariantCulture),
            _ => throw HarnessException.Invalid($"'{_verb}': 'window' must be a window id, 'main' or 'focused'."),
        };
    }

    /// <summary>An array of strings, or null when the argument is absent.</summary>
    public List<string>? StringList(string name)
    {
        if (!TryGet(name, out var v))
        {
            return null;
        }

        if (v.ValueKind != JsonValueKind.Array)
        {
            throw HarnessException.Invalid($"'{_verb}': '{name}' must be an array of strings.");
        }

        var list = new List<string>();
        foreach (var item in v.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
            {
                throw HarnessException.Invalid($"'{_verb}': '{name}' must be an array of strings.");
            }

            list.Add(item.GetString()!);
        }

        return list;
    }

    public string RequiredString(string name) =>
        String(name) ?? throw HarnessException.Invalid($"'{_verb}' needs '{name}' (a string).");

    public double? Number(string name)
    {
        if (!TryGet(name, out var v))
        {
            return null;
        }

        if (v.ValueKind != JsonValueKind.Number || !v.TryGetDouble(out var d) || !double.IsFinite(d))
        {
            throw HarnessException.Invalid($"'{_verb}': '{name}' must be a number.");
        }

        return d;
    }

    public int? Int(string name, int min, int max)
    {
        if (!TryGet(name, out var v))
        {
            return null;
        }

        if (v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out var i) || i < min || i > max)
        {
            throw HarnessException.Invalid($"'{_verb}': '{name}' must be an integer from {min} to {max}.");
        }

        return i;
    }

    public bool? Bool(string name)
    {
        if (!TryGet(name, out var v))
        {
            return null;
        }

        if (v.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            throw HarnessException.Invalid($"'{_verb}': '{name}' must be true or false.");
        }

        return v.GetBoolean();
    }

    /// <summary>One of a fixed set of words, matched exactly.</summary>
    public string? Choice(string name, params string[] allowed)
    {
        var s = String(name);
        if (s is not null && Array.IndexOf(allowed, s) < 0)
        {
            throw HarnessException.Invalid($"'{_verb}': '{name}' must be one of {string.Join(", ", allowed)} (got '{s}').");
        }

        return s;
    }
}
