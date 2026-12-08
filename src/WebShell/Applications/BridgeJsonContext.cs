using System.Text.Json.Serialization;

namespace WebShell;

[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(ApplicationRequest))]
[JsonSerializable(typeof(ApplicationReply))]
internal partial class BridgeJsonContext : JsonSerializerContext
{
}
