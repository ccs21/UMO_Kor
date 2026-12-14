using System.Collections.Generic;
using System.Text.RegularExpressions;

// Korean display text for present-box messages that come from login bonus data
// (official login bonus DLC and older saves). The stored message is never changed;
// only the text shown in the present list is translated.
public static class UMOPresentMessageKo
{
    private static readonly Dictionary<string, string> Fixed = new Dictionary<string, string>
    {
        { "100万DL記念のログインボーナスです。", "100만 다운로드 기념 로그인 보너스입니다." },
        { "150万DL記念のログインボーナスです。", "150만 다운로드 기념 로그인 보너스입니다." },
        { "200万DL記念ログインボーナスのプレゼントです。", "200만 다운로드 기념 로그인 보너스 선물입니다." },
        { "1周年記念ログインボーナスのプレゼントです。", "1주년 기념 로그인 보너스 선물입니다." },
        { "FireBomber登場記念のログインボーナスです。", "Fire Bomber 등장 기념 로그인 보너스입니다." },
        { "ハロウィンのログインボーナスです。", "할로윈 로그인 보너스입니다." },
        { "銀河新年☆娘々祭のログインボーナスです。", "은하 신년☆냥냥제 로그인 보너스입니다." },
        { "東京スカイツリーコラボ記念ログインボーナスです。", "도쿄 스카이트리 콜라보 기념 로그인 보너스입니다." },
        { "激情のワルキューレ 公開記念ログインボーナスです。", "「격정의 왈큐레」 공개 기념 로그인 보너스입니다." },
        { "ワルキューレ 3rd LIVEのログインボーナスです。", "왈큐레 3rd LIVE 로그인 보너스입니다." },
        { "バレンタインプレゼント♡", "밸런타인 선물♡" },
        { "ホワイトデープレゼント", "화이트데이 선물" },
        { "エイプリルフールログインボーナスのプレゼントです。", "만우절 로그인 보너스 선물입니다." },
        { "娘々ＧＷのログインボーナスです。", "냥냥 골든위크 로그인 보너스입니다." },
        { "JuneBrideのログインボーナスです。", "June Bride 로그인 보너스입니다." },
        { "LuckySEVENログインボーナスのプレゼントです。", "Lucky SEVEN 로그인 보너스 선물입니다." },
        { "Good job!リリース記念のログインボーナスです。", "Good job! 출시 기념 로그인 보너스입니다." },
    };

    private static readonly Dictionary<string, string> Names = new Dictionary<string, string>
    {
        { "バサラ", "바사라" }, { "美雲", "미쿠모" }, { "チャック", "척" }, { "ハヤテ", "하야테" },
        { "レイ", "레이" }, { "ミンメイ", "민메이" }, { "フレイア", "프레이아" }, { "シェリル", "셰릴" },
        { "メッサー", "메서" }, { "ロイド", "로이드" }, { "オズマ", "오즈마" }, { "アラド", "아라드" },
        { "ガムリン", "감린" }, { "ミレーヌ", "밀레느" }, { "ミラージュ", "미라쥬" }, { "キース", "키스" },
        { "未沙", "미사" }, { "ボーグ", "보그" }, { "マキナ", "마키나" }, { "ランカ", "란카" },
        { "カナメ", "카나메" }, { "レイナ", "레이나" }, { "アルト", "알토" },
    };

    private static readonly Regex Birthday = new Regex("^(.+)のバースデーログインボーナスです。$");
    private static readonly Regex Generic = new Regex("^(.+?)の?ログインボーナス(のプレゼント)?です。$");

    // Returns the Korean text, or null when the message is unknown (keep the original).
    public static string Translate(string message)
    {
        if (string.IsNullOrEmpty(message))
            return null;
        // Some source data prefixes messages with "__"; it was never meant to be shown.
        string text = message.Trim().TrimStart('_').Trim();
        string fixedText;
        if (Fixed.TryGetValue(text, out fixedText))
            return fixedText;
        Match birthday = Birthday.Match(text);
        if (birthday.Success)
        {
            string name;
            string who = birthday.Groups[1].Value;
            return (Names.TryGetValue(who, out name) ? name : who) + " 생일 로그인 보너스입니다.";
        }
        Match generic = Generic.Match(text);
        if (generic.Success)
            return generic.Groups[1].Value + " 로그인 보너스" + (generic.Groups[2].Success ? " 선물" : "") + "입니다.";
        return text != message ? text : null;
    }
}
