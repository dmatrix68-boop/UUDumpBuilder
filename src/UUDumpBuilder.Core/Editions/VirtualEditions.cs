using UUDumpBuilder.Core.Text;

namespace UUDumpBuilder.Core.Editions;

/// <summary>Eine zusätzliche (virtuelle) Edition, die der Converter aus einer Basis-Edition erzeugt.</summary>
/// <param name="Code">Name für vAutoEditions in ConvertConfig.ini.</param>
/// <param name="RequiredBase">Code der nötigen Basis-Edition (listeditions.php).</param>
public sealed record VirtualEdition(string Code, string RequiredBase)
{
    /// <summary>Anzeigename in der aktuellen Sprache (wie auf uupdump.net), Schlüssel „edition-&lt;Code&gt;“.</summary>
    public string DisplayName => Localizer.T("edition-" + Code);
}

public static class VirtualEditions
{
    public static IReadOnlyList<VirtualEdition> All { get; } =
    [
        new("CoreSingleLanguage", "CORE"),
        new("ProfessionalWorkstation", "PROFESSIONAL"),
        new("ProfessionalEducation", "PROFESSIONAL"),
        new("Education", "PROFESSIONAL"),
        new("Enterprise", "PROFESSIONAL"),
        new("ServerRdsh", "PROFESSIONAL"),
        new("IoTEnterprise", "PROFESSIONAL"),
        new("IoTEnterpriseK", "PROFESSIONAL"),
        new("ProfessionalWorkstationN", "PROFESSIONALN"),
        new("ProfessionalEducationN", "PROFESSIONALN"),
        new("EducationN", "PROFESSIONALN"),
        new("EnterpriseN", "PROFESSIONALN"),
    ];

    /// <summary>Basis-Editionen, die für die gewählten virtuellen Editionen zusätzlich geladen werden müssen.</summary>
    public static IReadOnlySet<string> RequiredBases(IEnumerable<string> virtualCodes)
    {
        var wanted = virtualCodes.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return All.Where(v => wanted.Contains(v.Code))
            .Select(v => v.RequiredBase)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
}
