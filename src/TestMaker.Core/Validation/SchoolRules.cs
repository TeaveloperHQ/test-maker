using System.Globalization;
using System.Text.RegularExpressions;
using TestMaker.Core.Models;
using TestMaker.Core.Text;

namespace TestMaker.Core.Validation;

/// <summary>선생님이 정한 학교 출제 규칙 검사(2026-12-07).</summary>
public static class SchoolRules
{
    static readonly Regex ComboRx = new(@"^[ㄱ-ㅎ](\s*,\s*[ㄱ-ㅎ])*$", RegexOptions.Compiled);
    static readonly Regex PointRx = new(@"(\d+(?:\.\d+)?)\s*점", RegexOptions.Compiled);
    const string Order = "ㄱㄴㄷㄹㅁㅂㅅㅇㅈㅊㅋㅌㅍㅎ";

    /// <summary>
    /// ㄱㄴㄷ 조합 선택지(2행 답) 순서: 고른 개수가 적은 것부터, 개수가 같으면 ㄱ→ㄴ→ㄷ 순.
    /// 예: ㄱ / ㄷ / ㄱ, ㄴ / ㄴ, ㄷ / ㄱ, ㄴ, ㄷ. 조합 선택지가 아니면 true.
    /// </summary>
    public static bool ComboOrderOk(IReadOnlyList<string> choices)
    {
        if (choices.Count < 2) return true;
        var keys = new List<int[]>();
        foreach (var c in choices)
        {
            var plain = InlineMarkup.ToPlain(c).Trim();
            if (!ComboRx.IsMatch(plain)) return true;
            keys.Add([.. plain.Where(ch => ch is >= 'ㄱ' and <= 'ㅎ').Select(ch => Order.IndexOf(ch))]);
        }
        for (int i = 1; i < keys.Count; i++)
            if (Compare(keys[i - 1], keys[i]) > 0) return false;
        return true;
    }

    static int Compare(int[] a, int[] b)
    {
        if (a.Length != b.Length) return a.Length.CompareTo(b.Length);
        for (int i = 0; i < a.Length; i++)
            if (a[i] != b[i]) return a[i].CompareTo(b[i]);
        return 0;
    }

    /// <summary>
    /// 서술형 해설의 채점 기준은 합산형: "A 1점 + B 1점 = 3점"처럼 부분점수를 더하면 배점이 되게 쓴다.
    /// ("모두 쓰면 2점, 하나만 쓰면 1점" 같은 택일형은 칸을 더하면 배점보다 커져 헷갈린다.)
    /// 채점 기준이 없거나 규칙에 맞으면 null.
    /// </summary>
    public static string? RubricProblem(string explanation, double points)
    {
        int at = explanation.IndexOf("채점 기준", StringComparison.Ordinal);
        if (at < 0) return null;
        var rubric = explanation[at..];
        int eq = rubric.LastIndexOf('=');
        if (eq < 0)
        {
            var all = PointRx.Matches(rubric);
            if (all.Count >= 2 || rubric.Contains("각 ") || rubric.Contains("하나만"))
                return $"채점 기준을 합산형으로 쓰세요: 'A 1점 + B 1점 = {Format.Points(points)}점'처럼 부분점수를 더하면 배점이 되게(택일형 '모두 2점, 하나만 1점'·'각 1점' 금지).";
            return null;
        }
        var parts = PointRx.Matches(rubric[..eq]).Select(m => Parse(m)).ToList();
        var totalMatch = PointRx.Match(rubric[eq..]);
        if (!totalMatch.Success || parts.Count == 0) return null;
        double total = Parse(totalMatch), sum = parts.Sum();
        if (Math.Abs(sum - total) > 1e-9)
            return $"채점 기준의 부분점수 합({Format.Points(sum)}점)이 적은 합계({Format.Points(total)}점)와 다릅니다.";
        if (Math.Abs(total - points) > 1e-9)
            return $"채점 기준 합계({Format.Points(total)}점)가 배점({Format.Points(points)}점)과 다릅니다.";
        return null;
    }

    static double Parse(Match m) => double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
}
