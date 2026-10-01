namespace Teta.Models;

/// <summary>Portuguese date labels, written out so they don't depend on ICU data.</summary>
public static class PtDates
{
    private static readonly string[] Days = ["domingo", "segunda-feira", "terça-feira", "quarta-feira", "quinta-feira", "sexta-feira", "sábado"];
    private static readonly string[] ShortDays = ["dom", "seg", "ter", "qua", "qui", "sex", "sáb"];
    private static readonly string[] Months = ["janeiro", "fevereiro", "março", "abril", "maio", "junho", "julho", "agosto", "setembro", "outubro", "novembro", "dezembro"];
    private static readonly string[] ShortMonths = ["jan", "fev", "mar", "abr", "mai", "jun", "jul", "ago", "set", "out", "nov", "dez"];

    /// <summary>The local date right now.</summary>
    public static DateOnly Today() => DateOnly.FromDateTime(DateTime.Now);

    /// <summary>"quinta-feira, 1 de outubro", plus the year when it isn't <paramref name="today"/>'s.</summary>
    public static string Long(DateOnly d, DateOnly today) =>
        $"{Days[(int)d.DayOfWeek]}, {d.Day} de {Months[d.Month - 1]}" + (d.Year == today.Year ? "" : $" de {d.Year}");

    /// <summary>"qui, 1 out", plus the year when it isn't <paramref name="today"/>'s.</summary>
    public static string Short(DateOnly d, DateOnly today) =>
        $"{ShortDays[(int)d.DayOfWeek]}, {d.Day} {ShortMonths[d.Month - 1]}" + (d.Year == today.Year ? "" : $" {d.Year}");

    /// <summary>"Hoje", "Amanhã" or "Ontem" when it fits, otherwise the date.</summary>
    public static string Relative(DateOnly d, DateOnly today, bool longForm = false)
    {
        if (d == today) return "Hoje";
        if (d == today.AddDays(1)) return "Amanhã";
        if (d == today.AddDays(-1)) return "Ontem";
        return longForm ? Long(d, today) : Short(d, today);
    }

    /// <summary>Upper-cases the first letter, for a date that starts a heading.</summary>
    public static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
}
