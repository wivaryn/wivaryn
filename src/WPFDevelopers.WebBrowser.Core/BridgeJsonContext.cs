using System.Text.Json.Serialization;

namespace WPFDevelopers.WebBrowser;

[JsonSerializable(typeof(string))]
internal partial class BridgeJsonContext : JsonSerializerContext
{
}
