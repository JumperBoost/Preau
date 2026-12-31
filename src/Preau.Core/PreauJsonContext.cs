using System.Text.Json;
using System.Text.Json.Serialization;
using Preau.Core.Aids;
using Preau.Core.Changes;
using Preau.Core.Checks;
using Preau.Core.Copies;
using Preau.Core.Link;
using Preau.Core.Locking;
using Preau.Core.Sessions;
using Preau.Core.Settings;
using Preau.Core.Updates;

namespace Preau.Core;

/// <summary>
/// Un champ absent d'un fichier garde sa valeur par défaut seulement si la propriété est en « set » :
/// avec « init », le code généré le remet à zéro.
/// </summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true)]
[JsonSerializable(typeof(PreauSettings))]
[JsonSerializable(typeof(Preferences))]
[JsonSerializable(typeof(SessionState))]
[JsonSerializable(typeof(CopyRecord))]
[JsonSerializable(typeof(UpdateManifest))]
[JsonSerializable(typeof(UpdateStatus))]
[JsonSerializable(typeof(IReadOnlyList<Aid>))]
[JsonSerializable(typeof(List<SystemChange>))]
[JsonSerializable(typeof(SoftwareList))]
[JsonSerializable(typeof(List<string>))]
[JsonSerializable(typeof(HealthReport))]
[JsonSerializable(typeof(Installation))]
[JsonSerializable(typeof(Request))]
[JsonSerializable(typeof(Reply))]
public sealed partial class PreauJsonContext : JsonSerializerContext;
