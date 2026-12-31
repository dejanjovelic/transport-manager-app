namespace TransportManager.Api.Domain;

/// <summary>
/// A country (<c>Država</c>) that a city belongs to. The production seed creates the approved list;
/// there is no page for countries.
/// </summary>
public sealed class Country
{
    public int Id { get; set; }

    /// <summary>The Serbian name shown to users.</summary>
    public required string Name { get; set; }

    /// <summary>The unique stable two-letter code, for example <c>RS</c>.</summary>
    public required string Code { get; set; }
}

/// <summary>The approved countries (docs/DESIGN.md, the country list of the trips feature).</summary>
public static class ApprovedCountries
{
    /// <summary>Every country the production seed guarantees, in seeding order.</summary>
    public static IReadOnlyList<(string Code, string Name)> All { get; } =
    [
        ("AL", "Albanija"),
        ("AD", "Andora"),
        ("AT", "Austrija"),
        ("BE", "Belgija"),
        ("BY", "Belorusija"),
        ("BA", "Bosna i Hercegovina"),
        ("BG", "Bugarska"),
        ("ME", "Crna Gora"),
        ("CZ", "Češka"),
        ("DK", "Danska"),
        ("EE", "Estonija"),
        ("FI", "Finska"),
        ("FR", "Francuska"),
        ("GR", "Grčka"),
        ("NL", "Holandija"),
        ("HR", "Hrvatska"),
        ("IE", "Irska"),
        ("IS", "Island"),
        ("IT", "Italija"),
        ("CY", "Kipar"),
        ("XK", "Kosovo"),
        ("LV", "Letonija"),
        ("LI", "Lihtenštajn"),
        ("LT", "Litvanija"),
        ("LU", "Luksemburg"),
        ("HU", "Mađarska"),
        ("MT", "Malta"),
        ("MD", "Moldavija"),
        ("MC", "Monako"),
        ("DE", "Nemačka"),
        ("NO", "Norveška"),
        ("PL", "Poljska"),
        ("PT", "Portugal"),
        ("RO", "Rumunija"),
        ("RU", "Rusija"),
        ("SM", "San Marino"),
        ("MK", "Severna Makedonija"),
        ("SK", "Slovačka"),
        ("SI", "Slovenija"),
        ("RS", "Srbija"),
        ("ES", "Španija"),
        ("CH", "Švajcarska"),
        ("SE", "Švedska"),
        ("TR", "Turska"),
        ("GB", "Ujedinjeno Kraljevstvo"),
        ("UA", "Ukrajina"),
        ("VA", "Vatikan")
    ];
}
