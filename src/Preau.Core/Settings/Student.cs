using System.Globalization;
using System.Text.Json.Serialization;

namespace Preau.Core.Settings;

/// <summary>Un élève suivi sur ce PC. Tous partagent le compte de contrôle, chacun a ses copies et ses préférences.</summary>
public sealed record Student
{
    public const string FirstId = Prefix + "1";

    private const string Prefix = "eleve-";

    /// <summary>« eleve-1 ». Nomme ses dossiers, donc ne change jamais, et ne dit pas de qui il s'agit.</summary>
    public required string Id { get; init; }

    /// <summary>Nomme les copies déposées sur la clé. Facultatif quand il n'y a qu'un élève.</summary>
    public string Name { get; set; } = "";

    /// <summary>Son compte Windows habituel. Null : il ouvre seulement le compte de contrôle.</summary>
    public string? AccountSid { get; set; }

    /// <summary>L'administrateur l'a retiré, mais il reste des copies : seule Gestion les montre encore.</summary>
    public bool IsRemoved { get; set; }

    [JsonIgnore]
    public string Label => Name.Length > 0 ? Name : $"Élève {ReadNumber(Id)}";

    /// <summary>Un identifiant qui n'a jamais servi : les copies d'un ancien élève ne vont pas à un nouveau.</summary>
    public static string CreateId(IEnumerable<string> used) =>
        Prefix + (used.Select(ReadNumber).DefaultIfEmpty(0).Max() + 1).ToString(CultureInfo.InvariantCulture);

    public static bool IsId(string id) => ReadNumber(id) > 0 && id == Prefix + ReadNumber(id).ToString(CultureInfo.InvariantCulture);

    private static int ReadNumber(string id) =>
        id.StartsWith(Prefix, StringComparison.Ordinal) && int.TryParse(id.AsSpan(Prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int number)
            ? number
            : 0;
}
