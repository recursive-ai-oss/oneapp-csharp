using System.Text.Json.Serialization;

namespace OneApp.Push.Tests;

[JsonSerializable(typeof(Dictionary<string, string>))]
internal sealed partial class PushTestJson : JsonSerializerContext;
