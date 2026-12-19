using System.Text.Json.Serialization;

namespace Wivaryn;

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(BrowserOptions))]
internal partial class BrowserOptionsJsonContext : JsonSerializerContext
{
}
