using System.Text.Json;
using System.Text.Json.Serialization;
using Preau.Core.Aids;
using Preau.Core.Copies;
using Preau.Core.Sessions;
using Preau.Core.Settings;
using Preau.Core.Updates;

namespace Preau.Core;

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true)]
[JsonSerializable(typeof(PreauSettings))]
[JsonSerializable(typeof(SessionState))]
[JsonSerializable(typeof(CopyRecord))]
[JsonSerializable(typeof(UpdateManifest))]
[JsonSerializable(typeof(IReadOnlyList<Aid>))]
public sealed partial class PreauJsonContext : JsonSerializerContext;
