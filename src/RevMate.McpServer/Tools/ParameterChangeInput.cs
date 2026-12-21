using System.ComponentModel;

namespace RevMate.McpServer.Tools;

/// <summary>
/// Одно изменение параметра для preview_set_parameters.
/// </summary>
public sealed class ParameterChangeInput
{
    [Description("Parameter name as returned by get_parameters.")]
    public string? Name { get; set; }

    [Description(
        "Optional parameter id from get_parameters. Use it when names are ambiguous, " +
        "localized or duplicated.")]
    public int? ParameterId { get; set; }

    [Description(
        "New value as text: text for String, integer for Integer (0/1 for yes/no), " +
        "number in project units for Double, element id for ElementId.")]
    public string Value { get; set; } = string.Empty;
}
