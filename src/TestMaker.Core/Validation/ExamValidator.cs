using TestMaker.Core.Models;
using TestMaker.Core.Text;

namespace TestMaker.Core.Validation;

public enum Severity { Warning, Error }

public sealed record ValidationIssue(Severity Severity, int? QuestionNumber, string Message)
{
    public override string ToString() =>
        $"[{(Severity == Severity.Error ? "오류" : "주의")}] {(QuestionNumber is int n ? $"{n}번: " : "")}{Message}";
}

/// <summary>출력 전에 시험지의 흔한 실수를 잡는다. 오류가 있으면 출력하지 않는다.</summary>
public static class ExamValidator
{
    public static IReadOnlyList<ValidationIssue> Validate(Exam exam, double? expectedTotal = 100)
    {
        var issues = new List<ValidationIssue>();
        if (exam.Questions.Count == 0)
            issues.Add(new(Severity.Error, null, "문항이 없습니다."));

        for (int i = 0; i < exam.Questions.Count; i++)
        {
            var q = exam.Questions[i];
            int n = i + 1;
            void Err(string m) => issues.Add(new(Severity.Error, n, m));
            void Warn(string m) => issues.Add(new(Severity.Warning, n, m));

            if (string.IsNullOrWhiteSpace(q.Stem)) Err("발문이 비어 있습니다.");
            if (q.TotalPoints <= 0) Err("배점이 0 이하입니다.");
            if (q.SubQuestions.Any(s => s.Points <= 0)) Err("배점이 0 이하인 소문항이 있습니다.");
            if (q.SubQuestions.Count > 0 && q.Points > 0 && Math.Abs(q.Points - q.TotalPoints) > 1e-9)
                Warn($"문항 배점({Format.Points(q.Points)})과 소문항 배점 합({Format.Points(q.TotalPoints)})이 다릅니다. 소문항 합을 씁니다.");
            if (q.Type == QuestionType.MultipleChoice && (q.SubQuestions.Count > 0 || q.Conditions is not null))
                Warn("선택형 문항에 소문항이나 <조건>이 있습니다. 서술형(Essay)으로 바꾸세요.");

            foreach (var text in AllText(q))
            {
                try
                {
                    InlineMarkup.Parse(text);
                    foreach (var eq in InlineMarkup.GluedEquations(text))
                        Warn($"수식 ${eq}$ 앞뒤에 글자가 붙어 있습니다. 변수·숫자가 섞인 식은 식 전체를 하나의 수식으로 쓰세요(예: $W - {{F}} over {{2}} = 9$).");
                    if (InlineMarkup.HasAsciiTilde(text))
                        Warn($"키보드 물결표 '~'가 있습니다. 범위 표시는 특수문자 '∼'로 쓰세요(예: (가)∼(다), 음력 7∼8일): {Clip(text)}");
                }
                catch (FormatException e) { Err(e.Message); }
            }

            if (q.Type == QuestionType.MultipleChoice)
            {
                if (q.Choices.Count < 2) Err("선택지가 2개 미만입니다.");
                if (q.Answer.Count == 0) Err("정답이 지정되지 않았습니다.");
                foreach (var a in q.Answer)
                    if (a < 1 || a > q.Choices.Count) Err($"정답 {a}번은 선택지 범위(1~{q.Choices.Count}) 밖입니다.");
                if (q.Choices.Distinct().Count() != q.Choices.Count) Warn("같은 내용의 선택지가 있습니다.");
                if (q.Choices.Any(c => c.TrimStart().Length > 0 && c.TrimStart()[0] is >= '①' and <= '⑳'))
                    Warn("선택지에 ①② 기호가 들어 있습니다. 기호는 자동으로 붙습니다.");
                if (!SchoolRules.ComboOrderOk(q.Choices))
                    Warn($"ㄱㄴㄷ 조합 선택지 순서가 학교 규칙과 다릅니다({string.Join(" / ", q.Choices)}). 고른 개수가 적은 것부터, 개수가 같으면 ㄱ→ㄴ→ㄷ 순으로 놓으세요(예: ㄱ / ㄷ / ㄱ, ㄴ / ㄴ, ㄷ / ㄱ, ㄴ, ㄷ). 정답 번호를 지켜야 하면 선택지 순서 대신 <보기> 문장을 바꾸세요.");
            }
            else
            {
                if (q.Choices.Count > 0) Warn("선택형이 아닌데 선택지가 있습니다. 출력되지 않습니다.");
                bool hasAnswer = !string.IsNullOrWhiteSpace(q.AnswerText)
                    || (q.SubQuestions.Count > 0 && q.SubQuestions.All(s => !string.IsNullOrWhiteSpace(s.AnswerText)));
                if (!hasAnswer) Warn("모범 답안이 없습니다.");
                if (q.Explanation is { } ex && SchoolRules.RubricProblem(ex, q.TotalPoints) is { } rubric) Warn(rubric);
            }

            if (q.Image is { } img && string.IsNullOrWhiteSpace(img.Path)) Err("그림 경로가 비어 있습니다.");
        }

        if (expectedTotal is double total && exam.Questions.Count > 0 && Math.Abs(exam.TotalPoints - total) > 1e-9)
            issues.Add(new(Severity.Warning, null, $"총점이 {Format.Points(exam.TotalPoints)}점입니다({Format.Points(total)}점이 아님)."));

        return issues;
    }

    static string Clip(string s)
    {
        int i = s.IndexOf('~');
        int a = Math.Max(0, i - 12), b = Math.Min(s.Length, i + 13);
        return (a > 0 ? "…" : "") + s[a..b] + (b < s.Length ? "…" : "");
    }

    static IEnumerable<string> AllText(Question q)
    {
        yield return q.Stem;
        if (q.StemAfter is not null) yield return q.StemAfter;
        if (q.Group is not null) yield return q.Group.Text;
        foreach (var c in q.Choices) yield return c;
        if (q.Box is not null) foreach (var l in q.Box.Lines) yield return l;
        if (q.Passage is not null) foreach (var l in q.Passage.Lines) yield return l;
        if (q.Conditions is not null) foreach (var l in q.Conditions.Lines) yield return l;
        foreach (var s in q.SubQuestions) yield return s.Text;
        // 정답·해설지에 나가는 글
        if (q.Explanation is not null) yield return q.Explanation;
        if (q.AnswerText is not null) yield return q.AnswerText;
        foreach (var s in q.SubQuestions) if (s.AnswerText is not null) yield return s.AnswerText;
    }
}
