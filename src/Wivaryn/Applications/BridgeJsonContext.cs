using System.Text.Json.Serialization;

namespace Wivaryn;

[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(ApplicationRequest))]
[JsonSerializable(typeof(ApplicationReply))]
internal partial class BridgeJsonContext : JsonSerializerContext
{
}
