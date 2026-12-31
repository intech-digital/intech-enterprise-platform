using System.Xml;

namespace Intech.Api.Procurement;

/// <summary>Says why a workbook is refused and where, so that the person can correct the file without help.</summary>
internal sealed class ProcurementWorkbookFault(string code, string? sheet = null, int? row = null, string? value = null, string[]? missing = null, string[]? sheets = null) : Exception
{
    internal string Code { get; } = code;
    internal string? Sheet { get; } = sheet;

    internal static bool Handles(Exception error) => error is ProcurementWorkbookFault or InvalidDataException or XmlException or OverflowException;

    internal static IResult Refuse(Exception error, string other) => Results.BadRequest(error is ProcurementWorkbookFault fault ? fault.Describe()
        : new { code = error is XmlException ? "workbook_damaged" : other });

    private object Describe() => new { code = Code, sheet = Sheet, row, value, missing, sheets };
}
