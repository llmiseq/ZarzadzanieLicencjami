using System.ComponentModel.DataAnnotations;

namespace LicenseManager.Api.Models;

// Administrator zarządza grupą niezależnie od kont i fizycznej struktury tabel.
public sealed class Workgroup
{
    public Guid Id { get; set; } = Guid.NewGuid();
    [MaxLength(100)] public required string Name { get; set; }
    [MaxLength(300)] public string Description { get; set; } = "";
    // Kolumny i powiązania starszej wersji zachowujemy, ale odczyt dostępu ich nie używa.
    public string PermissionsJson { get; set; } = "[]";
    // Szablon podpowiada dostęp w kreatorze. Autoryzacja korzysta z przydziałów użytkownika.
    public string? AccessTemplateJson { get; set; }
    public string HiddenModulesJson { get; set; } = "[]";
    public string? SupportTopicsJson { get; set; }
    public bool SupportEnabled { get; set; } = true;
    public List<WorkgroupTable> Tables { get; set; } = [];
}

public sealed class WorkgroupTable
{
    public Guid WorkgroupId { get; set; }
    public Guid ManagedTableId { get; set; }
}
