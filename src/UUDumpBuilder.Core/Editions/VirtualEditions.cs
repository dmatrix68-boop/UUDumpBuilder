namespace UUDumpBuilder.Core.Editions;

/// <summary>Eine zusätzliche (virtuelle) Edition, die der Converter aus einer Basis-Edition erzeugt.</summary>
/// <param name="Code">Name für vAutoEditions in ConvertConfig.ini.</param>
/// <param name="DisplayName">Anzeigename (wie auf uupdump.net).</param>
/// <param name="RequiredBase">Code der nötigen Basis-Edition (listeditions.php).</param>
public sealed record VirtualEdition(string Code, string DisplayName, string RequiredBase);

public static class VirtualEditions
{
    public static IReadOnlyList<VirtualEdition> All { get; } =
    [
        new("CoreSingleLanguage", "Windows Home (eine Sprache)", "CORE"),
        new("ProfessionalWorkstation", "Windows Pro für Workstations", "PROFESSIONAL"),
        new("ProfessionalEducation", "Windows Pro Education", "PROFESSIONAL"),
        new("Education", "Windows im Bildungsbereich", "PROFESSIONAL"),
        new("Enterprise", "Windows Enterprise", "PROFESSIONAL"),
        new("ServerRdsh", "Windows Enterprise – Multisession / Virtuelle Desktops", "PROFESSIONAL"),
        new("IoTEnterprise", "Windows IoT Enterprise", "PROFESSIONAL"),
        new("IoTEnterpriseK", "Windows IoT Enterprise-Abonnement", "PROFESSIONAL"),
        new("ProfessionalWorkstationN", "Windows Pro N für Workstations", "PROFESSIONALN"),
        new("ProfessionalEducationN", "Windows Pro Education N", "PROFESSIONALN"),
        new("EducationN", "Windows Education N", "PROFESSIONALN"),
        new("EnterpriseN", "Windows Enterprise N", "PROFESSIONALN"),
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
