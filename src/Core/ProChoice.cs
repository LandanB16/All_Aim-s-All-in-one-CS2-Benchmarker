namespace Cs2Benchmark.Core;

/// <summary>Which parts of the Pro events page are on. All of them can be turned off in the settings.</summary>
public sealed record ProChoice
{
    /// <summary>The page is in the navigation.</summary>
    public bool Shown { get; init; } = true;
    /// <summary>The pages of HLTV and FACEIT are shown in the app.</summary>
    public bool Web { get; init; } = true;
    public bool BlockAds { get; init; } = true;
    public bool AnswerCookies { get; init; } = true;
    /// <summary>PandaScore and FACEIT are asked when there is a key. Off keeps the keys.</summary>
    public bool Tables { get; init; } = true;

    public Json.Map ToMap() => new() { ["Shown"] = Shown, ["Web"] = Web, ["BlockAds"] = BlockAds, ["AnswerCookies"] = AnswerCookies, ["Tables"] = Tables };
    public static ProChoice From(Json.Map? m) => new() { Shown = m?.Flag("Shown") ?? true, Web = m?.Flag("Web") ?? true, BlockAds = m?.Flag("BlockAds") ?? true, AnswerCookies = m?.Flag("AnswerCookies") ?? true, Tables = m?.Flag("Tables") ?? true };
}
