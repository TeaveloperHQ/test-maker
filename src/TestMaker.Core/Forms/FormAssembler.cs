using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using TestMaker.Core.Models;
using TestMaker.Core.Text;
using static TestMaker.Core.Forms.Hx;

namespace TestMaker.Core.Forms;

public enum PlaceholderKind { Equation, Image }

/// <summary>XML로는 넣기 어려운 개체(수식·그림) 자리. 한글에서 이 글자를 찾아 개체로 바꾼다.</summary>
public sealed record Placeholder(string Key, PlaceholderKind Kind, string Value, double SizePt, double? WidthMm = null);

/// <summary>
/// 시험 + 학습한 양식 → HWPX. 학교 문서(base.hwpx)의 자리표시 문단을 문항 문단으로 바꾼다.
/// 모든 문단은 학교 스타일을 쓰므로 번호(개요/문단번호)·탭·상자 모양이 학교 것 그대로 따라온다.
/// 직접 서식은 문장 안 굵게/밑줄과 원안지 형광펜뿐이다.
/// </summary>
public sealed class FormAssembler
{
    static readonly Regex BoxLabelRx = new(@"^\s*[ㄱ-ㅎ]\s*\.\s*", RegexOptions.Compiled);
    const string Labels = "ㄱㄴㄷㄹㅁㅂㅅㅇㅈㅊㅋㅌㅍㅎ";

    readonly ExamForm form;
    readonly HeaderInfo header;
    readonly XElement boxes;
    readonly bool original;
    readonly List<Placeholder> placeholders = [];
    readonly string? examDir;
    readonly double defaultTabHu;

    FormAssembler(ExamForm form, HeaderInfo header, XElement boxes, bool original, string? examDir, double defaultTabHu)
    {
        this.form = form;
        this.header = header;
        this.boxes = boxes;
        this.original = original;
        this.examDir = examDir;
        this.defaultTabHu = defaultTabHu;
    }

    /// <summary>문서 기본 탭 간격(실제 HWPUNIT). secPr의 tabStopVal(실제 값), 없으면 tabStop의 절반, 그것도 없으면 4000.</summary>
    static double DefaultTab(XDocument section)
    {
        var sec = section.Descendants(Hp + "secPr").FirstOrDefault();
        if (sec is null) return 4000;
        int val = Attr(sec, "tabStopVal");
        if (val > 0) return val;
        int stop = Attr(sec, "tabStop");
        return stop > 0 ? stop / 2.0 : 4000;
    }

    /// <param name="original">원안지: 정답 선택지에 형광펜.</param>
    /// <returns>한글에서 채워야 할 수식·그림 자리표시.</returns>
    /// <param name="extraTokens">시험 정보 외 자리표시 값(예: 다 그린 뒤 알게 되는 쪽수).</param>
    public static IReadOnlyList<Placeholder> Assemble(Exam exam, ExamForm form, string formDir, string? examDir, string outputHwpx, bool original,
        IReadOnlyDictionary<string, string>? extraTokens = null)
    {
        File.Copy(Path.Combine(formDir, ExamForm.BaseFile), outputHwpx, overwrite: true);
        var boxesPath = Path.Combine(formDir, ExamForm.BoxesFile);
        var boxes = File.Exists(boxesPath) ? XElement.Load(boxesPath) : new XElement("boxes");

        using var zip = ZipFile.Open(outputHwpx, ZipArchiveMode.Update);
        var headerDoc = Load(zip, HeaderPart);
        var section = Load(zip, SectionPart);
        var a = new FormAssembler(form, new HeaderInfo(headerDoc), boxes, original, examDir, DefaultTab(section));

        var tokens = exam.Info.ToTokens(exam).ToDictionary();
        foreach (var (k, v) in extraTokens ?? new Dictionary<string, string>()) tokens[k] = v;
        FillTokens(section, tokens);
        var marker = section.Root!.Elements(Hp + "p").FirstOrDefault(p => Hx.Text(p).Contains(ExamForm.Marker))
            ?? throw new InvalidDataException($"양식의 base.hwpx에 문항 자리표시 {ExamForm.Marker}가 없습니다.");

        var paras = a.Questions(exam);
        if (paras.Count == 0) paras.Add(Hx.Para(form.Spacer.StyleId, form.Spacer.ParaPr, [EmptyRun(form.Spacer.CharPr)]));
        // 자리표시 문단에 붙어 있던 머리말/쪽번호/단 설정 컨트롤은 첫 문단 맨 앞으로 옮긴다.
        var ctrlRuns = marker.Elements(Hp + "run").Where(r => r.Elements().Any(e => e.Name == Hp + "secPr" || e.Name == Hp + "ctrl")).ToList();
        foreach (var r in ctrlRuns.AsEnumerable().Reverse()) paras[0].Elements(Hp + "run").First().AddBeforeSelf(new XElement(r));
        marker.ReplaceWith(paras);

        Replace(zip, HeaderPart, headerDoc);
        Replace(zip, SectionPart, section);
        ReplaceText(zip, "Preview/PrvText.txt", exam.Info.Title);
        return a.placeholders;
    }

    /// <summary>양식 머리·꼬리에 {{키}} 자리표시가 있는지.</summary>
    public static bool HasToken(string formDir, string key)
    {
        var section = Load(Path.Combine(formDir, ExamForm.BaseFile), SectionPart);
        return section.Descendants(Hp + "t").Any(t => t.Value.Contains("{{" + key + "}}"));
    }

    /// <summary>문서 전체(머리말·꼬리말 포함)의 {{키}}를 값으로 바꾼다. 한 글 조각 안에 있는 것만.</summary>
    static void FillTokens(XDocument section, IReadOnlyDictionary<string, string> tokens)
    {
        foreach (var x in section.Descendants(Hp + "t").SelectMany(t => t.Nodes().OfType<XText>()))
            foreach (var (k, v) in tokens)
                if (x.Value.Contains("{{" + k + "}}")) x.Value = x.Value.Replace("{{" + k + "}}", v);
    }

    // ── 문항 ─────────────────────────────────────────────────

    /// <summary>
    /// 문항 번호는 두 갈래로 센다: 선택형·단답형은 학교 문항 번호(1. 2. …), 서술형은 서술형 번호(서술형 1> …).
    /// 학교 양식에 서술형 견본이 있으면 서술형은 그 번호 체계·스타일로, 첫 서술형 앞에는 구역 머리("논술형 문항")를 넣는다.
    /// </summary>
    List<XElement> Questions(Exam exam)
    {
        var list = new List<XElement>();
        int n = 0, essayNo = 0;
        for (int i = 0; i < exam.Questions.Count; i++)
        {
            var q = exam.Questions[i];
            bool essay = q.Type == QuestionType.Essay;
            if (i > 0) for (int s = 0; s < form.SpacerLines; s++) list.Add(Empty(form.Spacer));
            int start = list.Count;
            if (essay && essayNo == 0 && form.Essay?.HasHeader == true && boxes.Element("essayHeader")?.Element(Hp + "p") is { } head)
            {
                var h = new XElement(head);
                if (Table(h) is { } t) t.SetAttributeValue("id", Random.Shared.Next(100_000_000, int.MaxValue));
                list.Add(h);
                list.Add(Empty(form.Spacer));
            }
            // 서술형 견본이 있는 양식만 서술형 번호를 따로 센다. 없으면 선택형 번호에 이어서 쓴다.
            if (essay && form.Essay is not null) essayNo++; else n++;

            if (q.Group is { } g)
            {
                var prefix = $"[{n}∼{n + Math.Max(1, g.Count) - 1}] ";
                list.Add(Para(form.GroupHeader, [Run(form.GroupHeader.CharPr, [prefix]), .. Rich(g.Text, form.GroupHeader.CharPr)]));
                if (g.Image is not null) list.Add(Figure(g.Image));
            }

            // 발문
            var stemStyle = essay && form.Essay is { } ep ? ep.Stem : form.Stem;
            bool pointsOnFirst = string.IsNullOrWhiteSpace(q.StemAfter);
            var stemRuns = new List<XElement>();
            if (!stemStyle.AutoNumber)
            {
                var number = essay && form.Essay is not null ? string.Format(form.Essay.NumberFormat, essayNo) : string.Format(form.NumberFormat, n);
                stemRuns.Add(Run(header.CharVariant(stemStyle.CharPr, true, false), [number]));
            }
            stemRuns.AddRange(Rich(q.Stem, stemStyle.CharPr));
            if (pointsOnFirst) stemRuns.AddRange(Points(q, stemStyle.CharPr));
            list.Add(Para(stemStyle, stemRuns));

            if (q.Image is not null) list.Add(Figure(q.Image));
            if (q.Passage is not null) list.Add(BoxPara("passage", form.PassageBox, q.Passage, labels: false));
            if (!pointsOnFirst)
                list.Add(Para(form.StemContinuation, [.. Rich(q.StemAfter!, form.StemContinuation.CharPr), .. Points(q, form.StemContinuation.CharPr)]));
            if (q.Box is not null) list.Add(BoxPara("view", form.ViewBox, q.Box, labels: true));

            switch (q.Type)
            {
                case QuestionType.MultipleChoice: list.AddRange(Choices(q)); break;
                case QuestionType.Essay: list.AddRange(EssayBody(q, form.Essay is not null ? essayNo : n)); break;
                // 단답형: 선택형 번호에 이어 쓰고, 답 줄만 둔다.
                case QuestionType.ShortAnswer: list.AddRange(AnswerLines(q)); break;
            }
            KeepTogether(list, start);
        }
        // 꼬리(확인 사항 상자 등)와 마지막 문항 사이도 문항 간격만큼 띄운다.
        for (int s = 0; s < form.SpacerLines && list.Count > 0; s++) list.Add(Empty(form.Spacer));
        return list;
    }

    /// <summary>
    /// 한 문항(묶음 머리·논술형 구역 머리부터 마지막 선택지·답 줄까지)이 단·쪽 경계에서 갈라지지 않게,
    /// 마지막 문단 말고는 '다음 문단과 함께', 모두 '문단 보호'로 둔다. 단보다 긴 문항은 한글이 알아서 나눈다.
    /// (선생님 요청 2026-12-07: 예상문제·시험지에서 문항이 잘려 손으로 고쳤던 것)
    /// </summary>
    void KeepTogether(List<XElement> list, int start)
    {
        for (int j = start; j < list.Count; j++)
        {
            var p = list[j];
            if (p.Name != Hp + "p") continue;
            p.SetAttributeValue("paraPrIDRef", header.KeepVariant(Attr(p, "paraPrIDRef"), withNext: j < list.Count - 1));
        }
    }

    /// <summary>발문 끝 배점. 소문항이 있으면 "[총 n점]".</summary>
    IEnumerable<XElement> Points(Question q, int charPr)
    {
        if (form.PointsFormat.Length == 0) return [];
        var fmt = q.SubQuestions.Count > 0 ? form.Essay?.TotalPointsFormat ?? "[총 {0}점]" : form.PointsFormat;
        return [Run(charPr, [" " + string.Format(fmt, Format.Points(q.TotalPoints))])];
    }

    /// <summary>서술형: &lt;조 건&gt; 상자 → 소문항 → 답 줄(견본이 있으면 그 줄, 없으면 빈 줄).</summary>
    IEnumerable<XElement> EssayBody(Question q, int essayNo)
    {
        if (q.Conditions is { } cond)
        {
            if (form.ConditionBox is not null) yield return BoxPara("condition", form.ConditionBox, cond, labels: false);
            else
            {
                // <보기> 견본을 빌린다: 줄의 ㄱ.ㄴ.ㄷ. 자동번호는 떼고, 제목은 <조 건>으로.
                BoxProto? borrowed = null;
                if (form.ViewBox is { } v)
                {
                    var plain = v.Line.Clone();
                    plain.ParaPr = header.Unnumbered(v.Line.ParaPr);
                    plain.AutoNumber = false;
                    borrowed = new BoxProto { Line = plain, AutoLabels = false };
                }
                yield return BoxPara("view", borrowed, cond, labels: false,
                    titleOverride: string.IsNullOrEmpty(cond.Title) || cond.Title == "<보기>" ? "<조 건>" : cond.Title);
            }
        }

        var sub = form.Essay?.Sub ?? form.StemContinuation;
        var subFmt = form.Essay?.SubNumberFormat ?? "{0}-{1}. ";
        for (int k = 0; k < q.SubQuestions.Count; k++)
        {
            var s = q.SubQuestions[k];
            var runs = new List<XElement> { Run(sub.CharPr, [string.Format(subFmt, essayNo, k + 1)]) };
            runs.AddRange(Rich(s.Text, sub.CharPr));
            if (form.PointsFormat.Length > 0) runs.Add(Run(sub.CharPr, [" " + string.Format(form.PointsFormat, Format.Points(s.Points))]));
            yield return Para(sub, runs);
        }

        foreach (var p in AnswerLines(q)) yield return p;
    }

    /// <summary>
    /// 답 쓰는 줄. 견본("∘ ____")이 있으면 앞 <see cref="Question.AnswerBullets"/>줄에만 "∘"를 두고
    /// 나머지 줄은 기호를 뗀 밑줄만(학교 지침: 요구하는 답 하나에 기호 하나). 견본이 없으면 빈 줄.
    /// </summary>
    IEnumerable<XElement> AnswerLines(Question q)
    {
        var line = form.Essay?.HasAnswerLine == true ? boxes.Element("answerLine")?.Element(Hp + "p") : null;
        int bullets = Math.Max(1, q.AnswerBullets ?? Math.Max(1, q.SubQuestions.Count));
        int lines = Math.Max(q.AnswerLines, line is null ? 0 : bullets);
        for (int l = 0; l < lines; l++)
        {
            if (line is null) { yield return Empty(form.Spacer); continue; }
            var p = new XElement(line);
            if (l >= bullets)
                foreach (var x in p.Descendants(Hp + "t").SelectMany(t => t.Nodes().OfType<XText>()).ToList())
                    x.Value = x.Value.Replace("∘", "").TrimStart();
            yield return p;
        }
    }

    // ── 선택지 ───────────────────────────────────────────────

    IEnumerable<XElement> Choices(Question q)
    {
        var layout = ChooseLayout(q.Choices);
        if (layout.Auto && BoxSharesChoiceNumbering(q, layout.Style))
        {
            // <보기> 줄(ㄱ.)이 선택지(①)와 같은 번호 목록의 아래 수준이면, 한글은 ㄱ.의 윗번호 ①을 이미 쓴 것으로 세어
            // 자동번호 선택지가 ②부터 시작한다(2026-12 예상문제 113번, 학생들이 찾음). 번호를 떼고 ①…을 직접 적는다.
            int pp = header.Unnumbered(layout.Style.ParaPr);
            for (int i = 0; i < q.Choices.Count; i++)
            {
                var runs = new List<XElement> { Run(layout.Style.CharPr, [Format.ChoiceMark(i + 1) + " "]) };
                runs.AddRange(Rich(q.Choices[i], layout.Style.CharPr));
                yield return Hx.Para(layout.Style.StyleId, pp, Highlight(q, i, runs));
            }
            yield break;
        }
        if (layout.Auto)
        {
            for (int i = 0; i < q.Choices.Count; i++)
                yield return Para(layout.Style, Highlight(q, i, Rich(q.Choices[i], layout.Style.CharPr)));
            yield break;
        }

        // 칸 맞춤: 줄을 줄당 개수만큼 같은 폭의 칸으로 나누고, 다음 칸 시작까지 필요한 탭 수를 계산한다.
        // (학교 견본의 탭 개수는 짧은 선택지 기준이라 그대로 쓰면 긴 선택지에서 넘친다.)
        int textStart = header.MarginHu(layout.Style.ParaPr, "left");
        int colHu = Templates.HwpUnit.FromMm(form.ColumnWidthMm);
        double emHu = SizePt(layout.Style.CharPr) * 100;
        var stops = header.TabStops(layout.Style.ParaPr);

        int idx = 0;
        for (int l = 0; l < layout.PerLine.Count; l++)
        {
            var runs = new List<XElement>();
            double slot = (colHu - textStart) / (double)layout.MaxPerLine;
            double x = textStart;
            for (int j = 0; j < layout.PerLine[l] && idx < q.Choices.Count; j++, idx++)
            {
                var choiceRuns = new List<XElement> { Run(layout.Style.CharPr, [Format.ChoiceMark(idx + 1) + " "]) };
                choiceRuns.AddRange(Rich(q.Choices[idx], layout.Style.CharPr));
                runs.AddRange(Highlight(q, idx, choiceRuns));
                x += (InlineMarkup.EstimateWidthEm(q.Choices[idx]) + 1.5) * emHu;

                bool lastInLine = j == layout.PerLine[l] - 1 || idx == q.Choices.Count - 1;
                if (lastInLine) continue;
                double target = textStart + slot * (j + 1);
                int tabs = 0;
                do { x = NextTabStop(x, stops); tabs++; } while (x < target - emHu / 2 && tabs < 20);
                runs.Add(Run(layout.Style.CharPr, Enumerable.Range(0, tabs).Select(_ => (object)Tab())));
            }
            yield return Para(layout.Style, runs);
        }
    }

    /// <summary>이 문항의 &lt;보기&gt; 줄 자동번호가 자동번호 선택지와 같은 번호 목록의 더 깊은 수준인지.</summary>
    bool BoxSharesChoiceNumbering(Question q, RoleStyle choice)
    {
        if (q.Box is null || q.Box.Lines.Count == 0 || form.ViewBox is not { } box || !box.Line.AutoNumber) return false;
        var c = header.HeadingOf(choice.ParaPr);
        var b = header.HeadingOf(box.Line.ParaPr);
        return c.IsNumbered && b.IsNumbered && c.NumberingId == b.NumberingId && b.Level > c.Level;
    }

    /// <summary>x 다음 탭 위치: 문단의 탭 정의, 그 뒤로는 문서 기본 탭 간격(단 왼쪽 끝 기준).</summary>
    double NextTabStop(double x, IReadOnlyList<int> stops)
    {
        foreach (var s in stops) if (s > x + 1) return s;
        return (Math.Floor(x / defaultTabHu) + 1) * defaultTabHu;
    }

    /// <summary>
    /// 줄 수가 적은 배치부터, 가장 긴 선택지("① " 포함)와 칸 사이 여유 한 글자가 칸에 들어가는 것을 고른다.
    /// 칸 = (단 폭 − 선택지 문단 왼쪽 여백) / 줄당 개수. 안 맞거나 선택지 수가 견본과 다르면 5행(자동번호).
    /// </summary>
    ChoiceLayout ChooseLayout(IReadOnlyList<string> choices)
    {
        var auto = form.ChoiceLayouts.FirstOrDefault(l => l.Auto) ?? form.ChoiceLayouts.Last();
        foreach (var l in form.ChoiceLayouts.Where(l => !l.Auto && l.Count == choices.Count).OrderBy(l => l.Lines))
        {
            double emMm = SizePt(l.Style.CharPr) * 0.3528;
            double needed = (choices.Max(c => InlineMarkup.EstimateWidthEm(c)) + 1.5 + 1) * emMm;
            double slot = (form.ColumnWidthMm - LeftMarginMm(l.Style.ParaPr)) / l.MaxPerLine;
            if (needed <= slot) return l;
        }
        if (auto.Auto) return auto;
        // 자동번호 스타일이 없는 양식: 한 줄에 하나씩 직접 입력
        return new ChoiceLayout { Lines = choices.Count, PerLine = [.. choices.Select(_ => 1)], Style = auto.Style };
    }

    IEnumerable<XElement> Highlight(Question q, int index, List<XElement> runs)
    {
        if (!original || !q.Answer.Contains(index + 1) || runs.Count == 0) return runs;
        var first = runs[0].Element(Hp + "t");
        var last = runs[^1].Element(Hp + "t");
        first?.AddFirst(MarkpenBegin());
        last?.Add(MarkpenEnd());
        return runs;
    }

    // ── 상자 ─────────────────────────────────────────────────

    /// <param name="titleOverride">다른 상자 견본을 빌려 쓸 때 제목 칸 글(예: &lt;보기&gt; 견본으로 &lt;조 건&gt; 상자).</param>
    XElement BoxPara(string key, BoxProto? proto, BoxContent content, bool labels, string? titleOverride = null)
    {
        var lines = content.Lines.Select((l, i) => (Text: l, Index: i)).ToList();
        string Line(string text, int i, bool auto) => !labels ? text
            : auto ? BoxLabelRx.Replace(text, "")
            : BoxLabelRx.IsMatch(text) ? text : $"{Labels[Math.Min(i, Labels.Length - 1)]}. {text}";

        var src = boxes.Element(key)?.Element(Hp + "p");
        if (proto is null || src is null)
        {
            // 견본이 없는 양식: 제목 + 줄을 이어지는 발문 모양으로.
            var p = new List<XElement>();
            var style = form.StemContinuation;
            var runs = new List<XElement>();
            if (content.Title.Length > 0) runs.Add(Run(style.CharPr, [content.Title]));
            foreach (var (t, i) in lines) { runs.Add(Run(style.CharPr, [new XElement(Hp + "lineBreak")])); runs.AddRange(Rich(Line(t, i, false), style.CharPr)); }
            return Para(style, runs);
        }

        var para = new XElement(src);
        var tbl = Table(para)!;
        tbl.SetAttributeValue("id", Random.Shared.Next(100_000_000, int.MaxValue));
        var cell = FormLearner.ContentCell(tbl);
        var sub = cell.Element(Hp + "subList")!;
        foreach (var p in sub.Elements(Hp + "p").ToList()) p.Remove();
        foreach (var (t, i) in lines)
            sub.Add(Para(proto.Line, Rich(Line(t, i, proto.AutoLabels), proto.Line.CharPr)));
        if (lines.Count == 0) sub.Add(Para(proto.Line, [EmptyRun(proto.Line.CharPr)]));
        if (titleOverride is not null)
        {
            // 내용 칸이 아닌 칸 중 글이 있는 칸이 제목 칸
            var title = tbl.Descendants(Hp + "tc").FirstOrDefault(tc => tc != cell && DeepText(tc).Trim().Length > 0);
            var ts = title?.Descendants(Hp + "t").ToList() ?? [];
            if (ts.Count > 0)
            {
                ts[0].Value = titleOverride;
                foreach (var extra in ts.Skip(1)) extra.Value = "";
            }
        }
        ShrinkRow(tbl, cell);
        return para;
    }

    /// <summary>
    /// 내용 칸이 있는 행의 높이를 최소로 줄여 내용만큼만 커지게 한다.
    /// (실제 시험지에서 뽑은 상자는 그림이 들어 있던 높이로 고정되어 있을 수 있다.)
    /// </summary>
    static void ShrinkRow(XElement tbl, XElement cell)
    {
        const int MinRow = 1000;
        int row = Attr(cell.Element(Hp + "cellAddr") ?? cell, "rowAddr");
        foreach (var tc in tbl.Descendants(Hp + "tc").Where(tc => Attr(tc.Element(Hp + "cellAddr") ?? tc, "rowAddr") == row))
            tc.Element(Hp + "cellSz")?.SetAttributeValue("height", MinRow);
        // 표 전체 높이 = 행마다 가장 높은 칸의 합
        int total = tbl.Elements(Hp + "tr").Sum(tr => tr.Elements(Hp + "tc").Select(tc => Attr(tc.Element(Hp + "cellSz") ?? tc, "height")).DefaultIfEmpty(0).Max());
        tbl.Element(Hp + "sz")?.SetAttributeValue("height", total);
    }

    // ── 그림 ─────────────────────────────────────────────────

    XElement Figure(QuestionImage img)
    {
        var path = Path.IsPathRooted(img.Path) || examDir is null ? img.Path : Path.Combine(examDir, img.Path);
        var key = $"#IMG{placeholders.Count + 1:D3}#";
        placeholders.Add(new Placeholder(key, PlaceholderKind.Image, path, 0, img.WidthMm ?? Math.Min(form.ColumnWidthMm - 6, 70)));
        return Para(form.Figure, [Run(form.Figure.CharPr, [key])]);
    }

    // ── 글 ──────────────────────────────────────────────────

    /// <summary>인라인 표기 → run 목록. 수식은 자리표시 글자로.</summary>
    List<XElement> Rich(string markup, int charPr)
    {
        var runs = new List<XElement>();
        foreach (var seg in InlineMarkup.Parse(markup))
        {
            int cp = header.CharVariant(charPr, seg.Bold, seg.Underline);
            if (seg.Color is { } color) cp = header.ColorVariant(cp, color);
            if (seg.Kind == SegmentKind.Equation)
            {
                var key = $"#EQ{placeholders.Count + 1:D3}#";
                placeholders.Add(new Placeholder(key, PlaceholderKind.Equation, seg.Text, SizePt(charPr)));
                runs.Add(Run(cp, [key]));
                continue;
            }
            var pieces = new List<object>();
            var parts = seg.Text.Split('\n');
            for (int i = 0; i < parts.Length; i++)
            {
                if (i > 0) pieces.Add(new XElement(Hp + "lineBreak"));
                if (parts[i].Length > 0) pieces.Add(parts[i]);
            }
            runs.Add(Run(cp, pieces));
        }
        return runs.Count > 0 ? runs : [EmptyRun(charPr)];
    }

    double LeftMarginMm(int paraPr) => Templates.HwpUnit.ToMm(header.MarginHu(paraPr, "left"));

    double SizePt(int charPr) => (header.CharPr(charPr) is { } c ? Attr(c, "height", 1000) : 1000) / 100.0;

    XElement Para(RoleStyle s, IEnumerable<XElement> runs) => Hx.Para(s.StyleId, s.ParaPr, runs);
    XElement Empty(RoleStyle s) => Hx.Para(s.StyleId, s.ParaPr, [EmptyRun(s.CharPr)]);
}
