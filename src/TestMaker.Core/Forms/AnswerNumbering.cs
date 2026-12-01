using System.Text.RegularExpressions;
using TestMaker.Core.Models;

namespace TestMaker.Core.Forms;

/// <param name="Label">시험지에 찍히는 번호. 예: "3", "서술형 1"</param>
/// <param name="No">번호의 숫자만(소문항 "1-2."에 쓴다).</param>
public sealed record NumberedQuestion(Question Question, string Label, int No);

/// <summary>
/// 정답지 번호를 시험지 본문(<see cref="FormAssembler"/>)과 같게 매긴다. 양식이 서술형을 따로 매기면
/// 선택형 1~n 다음에 서술형 1~m, 아니면 놓인 순서대로 이어서.
/// </summary>
public static class AnswerNumbering
{
    /// <summary>
    /// 양식의 서술형 견본. 자동 번호면 NumberFormat 대신 한글이 실제로 찍는 글자(base.hwpx의 번호 모양, 예: "논술형 ^1>")를 넣어 준다.
    /// </summary>
    public static EssayProto? EssayOf(ExamForm form, string formDir)
    {
        if (form.Essay is not { } essay) return null;
        if (!essay.Stem.AutoNumber) return essay;
        var info = new HeaderInfo(Hx.Load(Path.Combine(formDir, ExamForm.BaseFile), Hx.HeaderPart));
        var h = info.HeadingOf(essay.Stem.ParaPr);
        if (FormatOf(info.NumberingText(h.NumberingId, h.Level)) is { } printed) essay.NumberFormat = printed;
        return essay;
    }

    /// <summary>"논술형 ^1>" → "논술형 {0}>". 번호 자리가 없으면 null.</summary>
    public static string? FormatOf(string numberingText)
    {
        var escaped = numberingText.Replace("{", "{{").Replace("}", "}}");
        return Regex.IsMatch(escaped, @"\^\d+") ? Regex.Replace(escaped, @"\^\d+", "{0}") : null;
    }

    public static List<NumberedQuestion> Of(Exam exam, EssayProto? essay)
    {
        if (essay is null) return exam.Questions.Select((q, i) => new NumberedQuestion(q, (i + 1).ToString(), i + 1)).ToList();
        var normal = exam.Questions.Where(q => q.Type != QuestionType.Essay)
            .Select((q, i) => new NumberedQuestion(q, (i + 1).ToString(), i + 1));
        var essays = exam.Questions.Where(q => q.Type == QuestionType.Essay)
            .Select((q, i) => new NumberedQuestion(q, string.Format(essay.NumberFormat, i + 1).Trim().TrimEnd('>', '.', ')').Trim(), i + 1));
        return [.. normal, .. essays];
    }
}
