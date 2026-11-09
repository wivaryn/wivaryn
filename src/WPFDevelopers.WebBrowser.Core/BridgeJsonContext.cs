using System.Text.Json.Serialization;

namespace WPFDevelopers.WebBrowser;

[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(ApplicationRequest))]
[JsonSerializable(typeof(ApplicationReply))]
internal partial class BridgeJsonContext : JsonSerializerContext
{
}
