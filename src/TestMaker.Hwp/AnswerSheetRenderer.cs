using TestMaker.Core.Forms;
using TestMaker.Core.Models;
using TestMaker.Core.Templates;

namespace TestMaker.Hwp;

/// <summary>무엇을 그릴지: 정답표+해설(교사용), 정답만(한눈에 보는 칸표), 해설만(문항마다 정답과 해설).</summary>
public enum AnswerSheetPart { Both, Answers, Explanations }

/// <summary>정답표 + 해설. 학교 양식과 무관하게 A4 한 단으로 그린다.</summary>
public sealed class AnswerSheetRenderer(HwpSession session)
{
    readonly HwpWriter w = new(session);

    /// <param name="essay">시험지 양식의 서술형 견본. 있으면 서술형 번호를 시험지처럼 따로 매긴다.</param>
    public void Render(Exam exam, TextStyle baseStyle, EssayProto? essay = null, AnswerSheetPart part = AnswerSheetPart.Both)
    {
        var numbered = AnswerNumbering.Of(exam, essay);
        session.NewDocument();
        w.PageSetup(new PageProfile());
        var body = new TextStyle { FontHangul = baseStyle.FontHangul, FontLatin = baseStyle.FontLatin, SizePt = 10 };

        w.ParaShape(new ParaStyle { Align = ParaAlign.Center });
        w.CharShape(body.With(bold: true).Sized(16));
        var kind = part switch { AnswerSheetPart.Answers => "정답", AnswerSheetPart.Explanations => "해설", _ => "정답 및 해설" };
        w.Text($"{exam.Info.Title} {exam.Info.Subject} {kind}".Trim());
        w.BreakPara();
        w.CharShape(body);
        w.Text(string.Join("  ", new[] { exam.Info.Grade, $"{exam.Questions.Count}문항", $"총 {Format.Points(exam.TotalPoints)}점" }.Where(s => s.Length > 0)));
        w.BreakPara();
        w.BreakPara();

        // 유형 이름도 양식을 따른다("논술형 1" → 논술형).
        var essayName = essay?.NumberFormat.Contains("논술") == true ? "논술형" : "서술형";
        if (part == AnswerSheetPart.Answers) { Grid(); return; }
        if (part == AnswerSheetPart.Explanations) { Explanations(withAnswer: true); return; }

        // 본문 폭 180mm에서 표 바깥 여백을 뺀 만큼
        double[] widths = [22, 18, 116, 18];
        w.BeginTable(exam.Questions.Count + 2, widths);
        Row(["번호", "유형", "정답", "배점"], bold: true, first: true);
        foreach (var (q, label, no) in numbered)
            Row([label, q.Type == QuestionType.Essay ? essayName : TypeName(q.Type), AnswerOf(q, essay, no), Format.Points(q.TotalPoints)], bold: false, first: false);
        Row(["", "", "합계", Format.Points(exam.TotalPoints)], bold: true, first: false);
        w.ExitTable();

        w.BreakPara(); w.BreakPara();
        Explanations(withAnswer: false);

        void Explanations(bool withAnswer)
        {
            var explained = numbered.Where(x => withAnswer || !string.IsNullOrWhiteSpace(x.Question.Explanation)).ToList();
            if (explained.Count == 0) return;
            if (!withAnswer)
            {
                w.ParaShape(new ParaStyle { Align = ParaAlign.Left });
                w.CharShape(body.With(bold: true).Sized(12));
                w.Text("해설");
            }
            bool firstPara = withAnswer;
            foreach (var (q, label, no) in explained)
            {
                if (!firstPara) w.BreakPara();
                firstPara = false;
                w.ParaShape(new ParaStyle { Align = ParaAlign.Justify, LeftMarginPt = 0, IndentPt = -14, SpaceBeforePt = 4 });
                w.CharShape(body.With(bold: true));
                w.Text($"{label}. ");
                if (withAnswer)
                {
                    // 해설지만 보는 학생도 정답을 알 수 있게 [정답 …]을 앞에 둔다.
                    w.Text("[정답 ");
                    w.Rich(AnswerOf(q, essay, no).Replace("\n", " / "), body.With(bold: true));
                    w.CharShape(body.With(bold: true));
                    w.Text("] ");
                }
                if (!string.IsNullOrWhiteSpace(q.Explanation)) w.Rich(q.Explanation!, body);
            }
        }

        // 정답만: (번호|정답) 5쌍씩 칸표 — 문항이 많아도 몇 쪽 안에 들어간다.
        void Grid()
        {
            const int pairs = 5;
            int rows = (numbered.Count + pairs - 1) / pairs;
            var gw = Enumerable.Range(0, pairs).SelectMany(_ => new double[] { 11, 25 }).ToArray();
            w.BeginTable(rows + 1, gw);
            for (int c = 0; c < pairs * 2; c++)
            {
                if (c > 0) w.NextCell();
                w.ParaShape(new ParaStyle { Align = ParaAlign.Center, LineSpacingPercent = 130 });
                w.CharShape(body.With(bold: true));
                w.Text(c % 2 == 0 ? "번호" : "정답");
            }
            // 세로로 읽는다: 첫 열에 1~rows번, 다음 열에 이어서.
            for (int r = 0; r < rows; r++)
                for (int k = 0; k < pairs; k++)
                {
                    int i = k * rows + r;
                    var x = i < numbered.Count ? numbered[i] : null;
                    var (q, label, no) = (x?.Question, x?.Label ?? "", x?.No ?? 0);
                    w.NextCell();
                    w.ParaShape(new ParaStyle { Align = ParaAlign.Center, LineSpacingPercent = 130 });
                    w.CharShape(body.With(bold: true));
                    w.Text(q is null ? "" : label);
                    w.NextCell();
                    w.ParaShape(new ParaStyle { Align = q?.Type == QuestionType.MultipleChoice ? ParaAlign.Center : ParaAlign.Left, LineSpacingPercent = 130 });
                    if (q is null) { w.CharShape(body); w.Text(""); }
                    else w.Rich(AnswerOf(q, essay, no), body.Sized(9));
                }
            w.ExitTable();
        }

        void Row(string[] cells, bool bold, bool first)
        {
            for (int c = 0; c < cells.Length; c++)
            {
                if (!(first && c == 0)) w.NextCell();
                w.ParaShape(new ParaStyle { Align = c == 2 && !bold ? ParaAlign.Left : ParaAlign.Center, LineSpacingPercent = 130 });
                if (c == 2 && !bold) w.Rich(cells[c], body);
                else { w.CharShape(body.With(bold: bold)); w.Text(cells[c]); }
            }
        }
    }

    static string TypeName(QuestionType t) => t switch
    {
        QuestionType.MultipleChoice => "선택형",
        QuestionType.ShortAnswer => "단답형",
        _ => "서술형",
    };

    static string AnswerOf(Question q, EssayProto? essay, int no) => q.Type == QuestionType.MultipleChoice
        ? string.Join(", ", q.Answer.Select(Format.ChoiceMark))
        : q.SubQuestions.Count > 0
            ? string.Join("\n", q.SubQuestions.Select((s, k) => $"{(essay is null ? $"({k + 1}) " : string.Format(essay.SubNumberFormat, no, k + 1))}{s.AnswerText} [{Format.Points(s.Points)}점]"))
            : q.AnswerText ?? "";
}

static class TextStyleExtensions
{
    public static TextStyle Colored(this TextStyle s, string color)
    {
        var c = s.With();
        c.Color = color;
        return c;
    }

    public static TextStyle Sized(this TextStyle s, double pt)
    {
        var c = s.With();
        c.SizePt = pt;
        return c;
    }
}
