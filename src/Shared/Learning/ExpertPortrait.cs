using System.Text;

namespace LocalGPT.Learning.Exchange;

// Visual traits are cosmetic. Scores, permissions and tool choices never depend on a portrait.
/// <summary>Derives the visual traits of a specialist from its card.</summary>
internal sealed class ExpertPortrait(ExpertCard card)
{
    private bool Has(string family)=>card.Members.Concat(card.Partners ?? []).Any(m=>m.Contains(family,StringComparison.OrdinalIgnoreCase));
    private bool Llama => Has("llama");
    private bool Review => card.Avatar.Role=="check" || card.Results.Any(r=>r.Failed>0);
    private bool Artist => card.Avatar.Prop is "Camera" or "Brush" or "Palette";
    internal int Wobble => Llama ? 8 : Has("gemma") ? 4 : 2;
    internal string Trait => Llama ? "Chatterbox · rainbow tuft" : Has("gemma") ? "Proofreader · tiny eraser" :
        Has("smollm") ? "Stubborn · little frown" : Has("qwen") ? "Skeptic · raised eyebrow" : Review ? "Scout · inspection goggles" :
        Artist ? "Maker · star freckles" : "Guide · glowing crest";

    internal string Image()
    {
        if (!card.Avatar.Valid) throw new InvalidDataException();
        var color=card.Avatar.Color;
        var body=card.Form switch {
            1=>"M21 88Q18 49 51 35Q95 23 109 75Q121 118 65 116Q22 118 21 88",
            2=>"M19 93Q25 37 52 28Q93 14 109 93Q103 115 64 115Q26 115 19 93",
            _=>"M22 97Q33 78 21 56Q24 19 64 18Q104 19 107 56Q95 78 106 97Q92 115 64 112Q36 115 22 97"
        };
        var tuft=Llama ? """
            <path fill="#fff2b0" d="M37 41Q20 9 31 8Q46 10 51 35M76 34Q87 3 98 9Q105 18 90 44"/>
            <path d="M42 37Q64 9 86 37" fill="none" stroke="#f55c9d" stroke-width="9"/>
            <path d="M43 40Q64 14 85 40" fill="none" stroke="#ffcd5c" stroke-width="5"/>
            <path d="M46 41Q64 20 82 41" fill="none" stroke="#2cd8d0" stroke-width="4"/>
            """ : """<path fill="url(#horn)" d="M49 40Q51 26 70 7Q69 25 77 37Q59 46 49 40"/>""";
        var arms=card.Form<2?"":"""<path fill="url(#body)" d="M32 79Q-6 68 13 99Q25 109 32 92M96 79Q134 68 115 99Q103 109 96 92"/>""";
        var feet=card.Form<3?"":"""<path fill="#4a345c" d="M31 103Q13 127 54 118L54 105M98 103Q116 127 75 118L75 105"/>""";
        var wings=card.Form<4?"":"""<path fill="url(#horn)" d="M31 80Q-2 72 4 33L33 48M97 80Q130 72 124 33L95 48"/>""";
        var expression=Llama ? """
            <ellipse fill="#fff1d2" cx="65" cy="90" rx="22" ry="15"/>
            <path fill="#532144" d="M53 86Q66 92 77 85Q71 109 58 99Z"/>
            <path fill="#ff8bab" d="M59 97Q70 89 73 97Q66 106 59 97"/>
            <path fill="#aaf7fc" d="M102 39Q122 13 126 36Q130 49 112 49L104 55L106 46Z"/>
            <path stroke="#30274d" stroke-width="3" d="M111 37h2m2 0h2m2 0h2"/>
            """ : """<path fill="none" stroke="#351746" stroke-width="3" stroke-linecap="round" d="M54 88Q64 98 74 88"/>""";
        var ornament=Review ? """
            <g stroke="#ffdf8d" fill="none" stroke-width="3"><circle cx="44" cy="67" r="15"/><circle cx="84" cy="67" r="15"/><path d="M59 65H69"/></g>
            """ : Artist ? """<path fill="#fff8b6" d="M31 72l2 5 5 2-5 2-2 5-2-5-5-2 5-2zm62 0l2 5 5 2-5 2-2 5-2-5-5-2 5-2z"/>""" : "";
        var extra=Has("gemma") ? """<g transform="translate(14 6) rotate(16 98 57)"><rect x="94" y="34" width="9" height="48" rx="3" fill="#ffdb83"/><rect x="94" y="31" width="9" height="9" rx="2" fill="#fe82af"/><path d="M94 81L98 91L103 81Z" fill="#fff5c3"/></g>""" :
            Has("smollm") ? """<path stroke="#311938" stroke-width="4" stroke-linecap="round" d="M33 47l17 7m45-7l-17 7"/>""" :
            Has("qwen") ? """<path fill="none" stroke="#311938" stroke-width="4" stroke-linecap="round" d="M34 47Q42 36 52 43"/>""" : "";
        var image=$"""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 128 128">
            <defs><radialGradient id="body" cx=".35" cy=".2" r=".86"><stop stop-color="#fff5eb"/><stop offset=".48" stop-color="{color}"/><stop offset="1" stop-color="#493967"/></radialGradient>
            <linearGradient id="horn"><stop stop-color="#fffdef"/><stop offset=".5" stop-color="#ffbf64"/><stop offset="1" stop-color="#f365a6"/></linearGradient></defs>
            <ellipse cx="64" cy="116" rx="47" ry="6" fill="#241233" opacity=".24"/>
            {wings}{feet}{arms}<path fill="url(#body)" stroke="#43316a" stroke-width="2" d="{body}"/>{tuft}
            <g fill="#291a41"><ellipse cx="44" cy="67" rx="9" ry="12"/><ellipse cx="84" cy="67" rx="9" ry="12"/></g>
            <g fill="white"><circle r="4" cx="41" cy="63"/><circle r="4" cx="81" cy="63"/></g>
            {ornament}{expression}{extra}</svg>
            """;
        return "data:image/svg+xml;base64,"+Convert.ToBase64String(Encoding.UTF8.GetBytes(image));
    }
}
