using System.IO.Compression;
using TestMaker.Core;
using TestMaker.Core.Forms;
using TestMaker.Core.Templates;

namespace TestMaker.Hwp;

/// <summary>
/// 표준 시험지 양식을 만든다(개발용, 한글 필요).
///  1) 스타일·개요번호가 갖춰진 "표준 시험지 양식(B4).hwp"를 한글로 생성 — 선생님들이 앱 없이 바로 쓰는 배포용
///  2) 그 문서를 학교 양식과 똑같이 <see cref="FormLearner"/>로 학습 → 앱의 내장 기본 양식(forms/default)
///
/// 판형: B4 2단(학교 지필평가·학력평가와 같은 판형). 본문 한양신명조 11pt.
/// 모든 글은 스타일을 거친다 — 학교 사정에 맞게 스타일에서 글꼴·크기만 바꾸면 전체가 바뀐다.
/// 번호 체계: 문항 1. → 선택지 ① → 보기 ㄱ.  (5행 선택지만 자동번호, 2·3행은 원문자 직접 입력 + 칸에 맞춘 탭)
/// 머리 부분: 학교 지필평가형(결재란, 시험명·과목 상자, 유의사항). 학교마다 다르므로 학교 양식은 학습해서 쓴다.
/// </summary>
/// <summary>양식의 판형·글꼴·머리 부분. 견본 문항과 스타일 짜임은 모든 양식이 같다.</summary>
public sealed record FormDesign
{
    public required string Name { get; init; }
    public required PageProfile Page { get; init; }
    public ColumnProfile Columns { get; init; } = new() { Count = 2, GapMm = 8, Line = true };
    public string Font { get; init; } = "한양신명조";
    public double BodyPt { get; init; } = 11;
    /// <summary>배포용 .hwp 파일 이름(양식 폴더의 상위 폴더에 쓴다). 없으면 만들지 않는다.</summary>
    public string? DistributionFile { get; init; }
    /// <summary>배포용 파일에서 자리표시 대신 넣을 예시 글.</summary>
    public (string Token, string Text)[] DistributionText { get; init; } = [];
    /// <summary>예상문제지 머리 부분(교표 + 제목 + 이름 칸). null이면 학교 지필평가형(결재란·시험명 상자·유의사항).</summary>
    public string? EmblemPath { get; init; }

    /// <summary>표준 시험지(B4 257×364mm, 좌우 19mm·위아래 10mm, 2단 간격 8mm → 단 폭 105.5mm: 학교 지필평가 시험지와 같은 값).</summary>
    public static readonly FormDesign Standard = new()
    {
        Name = "표준(B4)",
        Page = new()
        {
            WidthMm = 257, HeightMm = 364,
            MarginLeftMm = 19, MarginRightMm = 19, MarginTopMm = 10, MarginBottomMm = 10, HeaderMm = 11, FooterMm = 10,
        },
        DistributionFile = DefaultFormBuilder.DistributionFile,
        DistributionText =
        [
            ("{{제목}}", "○○○○학년도 ○학기 ○차 지필평가"),
            ("{{과목띄움}}", "과    목"),
            ("{{학년}}", "○학년"),
            ("{{일시}}", "○○○○년 ○월 ○일 ○교시"),
            ("{{학교}}", "○○중학교"),
            ("{{쪽수}}", "○"),
            ("{{문항수}}", "○○"),
            ("{{총점}}", "100"),
        ],
    };

    /// <summary>
    /// 예상문제지(A4 2단, 단 폭 86mm). 정기시험지(B4)와 판형·머리 모양이 달라 섞이지 않는다.
    /// 교표 그림은 학교 자료라 저장소에 두지 않고 만들 때 경로로 받는다.
    /// </summary>
    public static FormDesign Practice(string emblemPath) => new()
    {
        Name = "예상문제(A4)",
        Page = new()
        {
            WidthMm = 210, HeightMm = 297,
            MarginLeftMm = 15, MarginRightMm = 15, MarginTopMm = 12, MarginBottomMm = 12, HeaderMm = 8, FooterMm = 8,
        },
        BodyPt = 10.5,
        EmblemPath = emblemPath,
        DistributionFile = "예상문제 양식(A4).hwp",
        DistributionText =
        [
            ("{{제목}}", "○○○○학년도 ○학기 ○차 정기시험 대비"),
            ("{{학년}}", "○학년"),
            ("{{과목}}", "과목"),
            ("{{학교}}", "○○중학교"),
            ("{{문항수}}", "○○"),
        ],
    };
}

public static class DefaultFormBuilder
{
    public const string DistributionFile = "표준 시험지 양식(B4).hwp";
    /// <summary>예상문제지 머리의 초록색(늘 푸른 소나무 빛).</summary>
    const string Green = "#1B6B3A";
    const int StemHang = 1650;    // 문항 번호 자리(11pt 글자 "10." 너비 정도)
    const int ChoiceHang = 1400;  // ① 자리
    const int ViewHang = 1650;    // ㄱ. 자리
    const int EssayHang = 5200;   // "서술형 1>" 자리
    const int SubHang = 2600;     // "2-1." 자리

    static TextStyle BodyOf(FormDesign d) => new() { FontHangul = d.Font, FontLatin = d.Font, SizePt = d.BodyPt };

    /// <param name="formDir">내장 양식 폴더(forms/default). 배포용 .hwp는 그 상위 폴더에 쓴다.</param>
    public static FormLearnResult Build(string formDir, Action<string>? log = null) => Build(formDir, FormDesign.Standard, log);

    /// <param name="formDir">만들 양식 폴더. 배포용 .hwp는 그 상위 폴더에 쓴다.</param>
    public static FormLearnResult Build(string formDir, FormDesign design, Action<string>? log = null)
    {
        var work = Directory.CreateTempSubdirectory("testmaker_defaultform_").FullName;
        try
        {
            using var session = new HwpSession();
            var blank = Path.Combine(work, "blank.hwpx");
            session.NewDocument();
            session.SaveAs(blank, HwpFormat.Hwpx);
            session.NewDocument(); // 파일 잠금 해제

            var styled = Path.Combine(work, "styled.hwpx");
            File.Copy(blank, styled);
            var ids = AddStyles(styled, design);

            var source = Path.Combine(work, "standard.hwpx");
            session.Open(styled);
            WriteSample(new HwpWriter(session), ids, design, work, log ?? (_ => { }));
            session.SaveAs(source, HwpFormat.Hwpx); // 앱용: {{자리표시}} 그대로
            session.NewDocument();

            // 스타일 지정과 <보 기> 상자 모양은 XML에서 한다(COM 스타일 적용은 가끔 대화상자를 띄워 멈춘다,
            // 칸 합치기·칸별 테두리도 XML이 확실하다).
            FinishInXml(source, ids);
            log?.Invoke("스타일·<보기> 상자");

            // 배포용: 앱 없이 쓰는 선생님이 바로 고쳐 쓰도록 자리표시를 예시 글로 바꿔 저장
            session.Open(source);
            var w = new HwpWriter(session);
            foreach (var (token, text) in design.DistributionText) w.ReplaceAll(token, text);
            if (design.DistributionFile is { } file)
                session.SaveAs(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(formDir))!, file), HwpFormat.Hwp);
            session.NewDocument();

            var result = FormLearner.Learn(source, [], design.Name);
            result.Form.LearnedFrom = [design.DistributionFile ?? design.Name];
            Folders.Delete(formDir);   // OneDrive가 읽기 전용으로 표시한 폴더도 지운다
            result.Save(formDir);
            session.Open(Path.Combine(formDir, ExamForm.BaseFile)); // 열리는지 확인
            return result;
        }
        finally
        {
            try { Directory.Delete(work, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    static void FinishInXml(string hwpx, StyleIds ids)
    {
        using var zip = ZipFile.Open(hwpx, ZipArchiveMode.Update);
        var header = Hx.Load(zip, Hx.HeaderPart);
        var section = Hx.Load(zip, Hx.SectionPart);
        var info = new HeaderInfo(header);
        if (StyleTags.Apply(section, info) == 0) throw new InvalidOperationException("스타일 표시를 찾지 못했습니다.");
        StyleBoxParagraphs(section, info, ids);
        var tbl = ViewBoxShape.Find(section) ?? throw new InvalidOperationException("견본의 <보기> 상자를 찾지 못했습니다.");
        ViewBoxShape.Apply(tbl, info);
        // <조 건> 상자도 같은 모양으로, 서술형 발문 글자 위치에 맞춘다.
        var cond = ViewBoxShape.Find(section, "조건") ?? throw new InvalidOperationException("견본의 <조 건> 상자를 찾지 못했습니다.");
        ViewBoxShape.Apply(cond, info);
        var condPara = cond.Ancestors(Hx.Hp + "p").Last();
        var contStyle = info.Style(ids.Cont)!;
        condPara.SetAttributeValue("styleIDRef", ids.Cont);
        condPara.SetAttributeValue("paraPrIDRef", Hx.Attr(contStyle, "paraPrIDRef"));
        cond.Element(Hx.Hp + "pos")?.SetAttributeValue("horzRelTo", "PARA");
        Hx.Replace(zip, Hx.HeaderPart, header);
        Hx.Replace(zip, Hx.SectionPart, section);
    }

    /// <summary>
    /// 견본 문항 안의 상자(자료·보기) 문단: "이어지는 발문" 스타일을 주고, 표 위치 기준을 단이 아닌 문단으로 바꿔
    /// 발문 글자 위치에 맞춘다. (표 앞에 스타일 표시를 넣으면 한글이 표를 다른 문단으로 떼어 빈 줄이 생긴다 — 실측)
    /// 머리 부분(결재란·유의사항)과 꼬리(확인 사항) 상자는 그대로 둔다.
    /// </summary>
    static void StyleBoxParagraphs(System.Xml.Linq.XDocument section, HeaderInfo info, StyleIds ids)
    {
        var paras = section.Root!.Elements(Hx.Hp + "p").ToList();
        string Id(int v) => v.ToString();
        int first = paras.FindIndex(p => (string?)p.Attribute("styleIDRef") == Id(ids.Stem));
        var choiceStyles = new[] { ids.ChoiceAuto, ids.Choice2, ids.Choice3, ids.Choice5 }.Select(Id).ToHashSet();
        int lastChoice = paras.FindLastIndex(p => choiceStyles.Contains((string?)p.Attribute("styleIDRef") ?? ""));
        var cont = info.Style(ids.Cont)!;
        for (int i = first + 1; i < lastChoice; i++)
        {
            var tbl = Hx.Table(paras[i]);
            if (tbl is null) continue;
            paras[i].SetAttributeValue("styleIDRef", ids.Cont);
            paras[i].SetAttributeValue("paraPrIDRef", Hx.Attr(cont, "paraPrIDRef"));
            tbl.Element(Hx.Hp + "pos")?.SetAttributeValue("horzRelTo", "PARA");
        }
    }

    sealed record StyleIds(int Stem, int Cont, int ChoiceAuto, int Choice5, int Choice3, int Choice2, int View, int ViewTitle, int Passage, int Figure, int Group,
        int Essay, int EssaySub, int Condition, int AnswerLine);

    static StyleIds AddStyles(string hwpx, FormDesign d)
    {
        var Page = d.Page; var Columns = d.Columns; var Font = d.Font; var BodyPt = d.BodyPt;
        using var zip = ZipFile.Open(hwpx, ZipArchiveMode.Update);
        var doc = Hx.Load(zip, Hx.HeaderPart);
        var h = new HeaderInfo(doc);

        var font = h.AddFont(Font);
        int body = h.AddCharShape(font, BodyPt);
        int bold = h.AddCharShape(font, BodyPt, bold: true);
        h.SetStyleCharShape(0, body); // 바탕글도 본문 글꼴로
        int num = h.AddNumbering((1, "DIGIT", "^1.", bold), (2, "CIRCLED_DIGIT", "^2", null), (3, "HANGUL_JAMO", "^3.", null));

        // 선택지 칸 탭: 번호 뒤 글자 폭을 n등분. 탭 위치는 문단 여백이 아니라 단 왼쪽 끝 기준이다(실측).
        int colHu = HwpUnit.FromMm(Columns.ColumnWidthMm(Page));
        int text = colHu - StemHang;
        int Tabs(int n) => h.AddTabStops([.. Enumerable.Range(1, n - 1).Select(i => StemHang + text * i / n)]);

        // 번호 문단: 번호는 왼쪽 여백 위치, 둘째 줄부터는 번호 뒤 글자 위치(내어쓰기) — 실측
        int pStem = h.AddParaShape(new() { Heading = "NUMBER", NumberingId = num, Level = 0, Indent = -StemHang });
        int pCont = h.AddParaShape(new() { Left = StemHang });
        int pChoiceAuto = h.AddParaShape(new() { Heading = "NUMBER", NumberingId = num, Level = 1, Left = StemHang, Indent = -ChoiceHang, Align = "LEFT" });
        int pChoice5 = h.AddParaShape(new() { Left = StemHang, Align = "LEFT", TabPr = Tabs(5) });
        int pChoice3 = h.AddParaShape(new() { Left = StemHang, Align = "LEFT", TabPr = Tabs(3) });
        int pChoice2 = h.AddParaShape(new() { Left = StemHang, Align = "LEFT", TabPr = Tabs(2) });
        int pView = h.AddParaShape(new() { Heading = "NUMBER", NumberingId = num, Level = 2, Left = 0, Indent = -ViewHang, LineSpacing = 150 });
        int pCenter = h.AddParaShape(new() { Align = "CENTER" });
        int pPassage = h.AddParaShape(new() { LineSpacing = 150 });
        int pGroup = h.AddParaShape(new() { });

        // 서술형: 선택형과 다른 번호 체계("서술형 1>"), 소문항(2-1.), <조 건> 줄, 답 쓰는 줄(단 끝까지 밑줄 탭)
        int essayNum = h.AddNumbering((1, "DIGIT", "서술형 ^1>", bold));
        int pEssay = h.AddParaShape(new() { Heading = "NUMBER", NumberingId = essayNum, Level = 0, Indent = -EssayHang });
        int pEssaySub = h.AddParaShape(new() { Left = StemHang + SubHang, Indent = -SubHang });
        int pCondition = h.AddParaShape(new() { LineSpacing = 150 });
        int pAnswer = h.AddParaShape(new() { Left = StemHang, Align = "LEFT", TabPr = h.AddTabStop(colHu - 200, "RIGHT", "SOLID") });

        var ids = new StyleIds(
            Stem: h.AddStyle("문항", pStem, body),
            Cont: h.AddStyle("이어지는 발문", pCont, body),
            ChoiceAuto: h.AddStyle("선택지 자동번호", pChoiceAuto, body),
            Choice5: h.AddStyle("선택지 1행(5칸)", pChoice5, body),
            Choice3: h.AddStyle("선택지 2행(3칸)", pChoice3, body),
            Choice2: h.AddStyle("선택지 3행(2칸)", pChoice2, body),
            View: h.AddStyle("보기", pView, body),
            ViewTitle: h.AddStyle("보기 제목", pCenter, body),
            Passage: h.AddStyle("자료", pPassage, body),
            Figure: h.AddStyle("그림", pCenter, body),
            Group: h.AddStyle("묶음 문항", pGroup, bold),
            Essay: h.AddStyle("서술형 문항", pEssay, body),
            EssaySub: h.AddStyle("서술형 소문항", pEssaySub, body),
            Condition: h.AddStyle("조건", pCondition, body),
            AnswerLine: h.AddStyle("답 쓰는 줄", pAnswer, body));
        Hx.Replace(zip, Hx.HeaderPart, doc);
        return ids;
    }

    /// <summary>머리 부분(학교 지필평가형)과 견본 문항(학습기가 역할별 견본을 뽑을 수 있는 구성), 꼬리(확인 사항).</summary>
    static void WriteSample(HwpWriter w, StyleIds s, FormDesign d, string work, Action<string> log)
    {
        var Page = d.Page; var Columns = d.Columns; var Body = BodyOf(d);
        double bodyMm = Page.BodyWidthMm - 2;
        double colMm = Columns.ColumnWidthMm(Page);
        double boxMm = colMm - StemHang / 100.0 * 0.3528 - 2;
        w.AssumeEmptyParagraph();
        w.PageSetup(Page);
        log("쪽 설정"); w.PageNumber(); log("쪽 번호");

        var small = Body.Sized(10);
        if (d.EmblemPath is { } emblem) PracticeHead(w, d, emblem, work, log);
        else
        {
            // ── 머리 부분: 결재란 ──
            w.ParaShape(new ParaStyle { Align = ParaAlign.Center, LineSpacingPercent = 130 });
            // 첫 줄: 칸 이름, 둘째 줄: 서명 칸(출제교사 칸에는 "(인)" 자리)
            w.BeginTable(2, [24, 80, 28, 28, 28, 28]);
            string[] head = ["출제교사", "", "계", "부 장", "교 감", "교 장"];
            string[] sign = ["", "(인)                    (인)", "", "", "", ""];
            for (int i = 0; i < head.Length * 2; i++)
            {
                if (i > 0) w.NextCell();
                w.ParaShape(new ParaStyle { Align = ParaAlign.Center, LineSpacingPercent = 130 });
                w.CharShape(small);
                var text = i < head.Length ? head[i] : sign[i - head.Length];
                if (i >= head.Length) w.BreakPara(); // 서명 칸 높이
                w.Text(text);
            }
            w.ExitTable();

            log("결재란");
            // ── 시험명·과목 상자 ──
            w.ParaShape(new ParaStyle { Align = ParaAlign.Center, LineSpacingPercent = 150 });
            w.BeginTable(1, [bodyMm]);
            w.ParaShape(new ParaStyle { Align = ParaAlign.Center, LineSpacingPercent = 150 });
            w.CharShape(Body.With(bold: true).Sized(13));
            w.Text("{{제목}}");
            w.BreakPara();
            w.CharShape(Body.With(bold: true).Sized(22));
            w.Text("{{학년}}  {{과목띄움}}");
            w.BreakPara();
            w.CharShape(Body.With(bold: true));
            w.Text("{{일시}}        {{학교}}   {{학년}} (    )반 (    )번   성명 (                    )");
            w.ExitTable();

            log("제목 상자"); w.Columns(Columns); log("다단");

            // ── 유의사항 상자(1단 위) ──
            w.ParaShape(new ParaStyle { Align = ParaAlign.Left });
            w.BeginTable(1, [colMm - 2]);
            w.ParaShape(new ParaStyle { Align = ParaAlign.Left, LeftMarginPt = 12, IndentPt = -12, LineSpacingPercent = 140 });
            w.CharShape(small.With(bold: true));
            w.Text("※ 답안지에 학년, 반, 번호, 성명을 정확히 표기하시오.");
            w.BreakPara();
            w.Text("※ 선택형 문제의 답을 골라 답안지의 해당란에 표기하시오.");
            w.BreakPara();
            w.Text("※ 시험지 {{쪽수}}쪽, {{문항수}}문항, {{총점}}점 만점입니다. 문항에 따라 배점이 다릅니다.");
            w.ExitTable();
            Tag(w, s.Cont);
            w.BreakPara();
        }
        log("유의사항");
        // ── 견본 문항 ──
        // 1번: 자료 상자 → 이어지는 발문 → <보기> → 2행(3+2) 선택지
        Tag(w, s.Stem);
        w.Text("다음은 어떤 실험 과정을 나타낸 것이다.");
        w.BreakPara();
        w.BeginTable(1, [boxMm]);
        Tag(w, s.Passage);
        w.Text("(가) 첫째 과정");
        w.BreakPara();
        Tag(w, s.Passage);
        w.Text("(나) 둘째 과정");
        w.ExitTable();
        Tag(w, s.Cont);
        w.Text("이에 대한 설명으로 옳은 것만을 <보기>에서 있는 대로 고른 것은? [3점]");
        w.BreakPara();
        w.BeginTable(2, [boxMm]);
        Tag(w, s.ViewTitle);
        w.Text("<보 기>");
        w.NextCell();
        Tag(w, s.View);
        w.Text("첫째 진술");
        w.BreakPara();
        Tag(w, s.View);
        w.Text("둘째 진술");
        w.BreakPara();
        Tag(w, s.View);
        w.Text("셋째 진술");
        w.ExitTable();
        Choices(w, s.Choice3, ["① ㄱ\t② ㄴ\t③ ㄱ, ㄴ", "④ ㄴ, ㄷ\t⑤ ㄱ, ㄴ, ㄷ"]);
        Gap(w, s);

        // 2번: 5행(자동번호)
        Tag(w, s.Stem);
        w.Text("다음 중 옳은 것은? [3점]");
        w.BreakPara();
        foreach (var c in new[] { "첫째 선택지", "둘째 선택지", "셋째 선택지", "넷째 선택지", "다섯째 선택지" })
        {
            Tag(w, s.ChoiceAuto);
            w.Text(c);
            w.BreakPara();
        }
        Gap(w, s);

        // 3번: 3행(2+2+1)
        Tag(w, s.Stem);
        w.Text("다음 중 옳은 것은? [3점]");
        w.BreakPara();
        Choices(w, s.Choice2, ["① 가\t② 나", "③ 다\t④ 라", "⑤ 마"]);
        Gap(w, s);

        // [4∼5] 묶음 + 4번: 1행(5칸)
        Tag(w, s.Group);
        w.Text("[4∼5] 다음 글을 읽고 물음에 답하시오.");
        w.BreakPara();
        Tag(w, s.Stem);
        w.Text("빈칸에 알맞은 것은? [3점]");
        w.BreakPara();
        Choices(w, s.Choice5, ["① 1\t② 2\t③ 3\t④ 4\t⑤ 5"]);
        Gap(w, s);

        // 5번: 5행
        Tag(w, s.Stem);
        w.Text("다음 중 옳지 않은 것은? [3점]");
        w.BreakPara();
        foreach (var c in new[] { "가", "나", "다", "라", "마" })
        {
            Tag(w, s.ChoiceAuto);
            w.Text(c);
            w.BreakPara();
        }
        Gap(w, s);

        // ── 서술형 구역: 머리 상자 → 서술형 1>(<조 건> + 답 줄) → 서술형 2>(소문항) ──
        w.ParaShape(new ParaStyle { Align = ParaAlign.Center });
        w.BeginTable(1, [60]);
        w.ParaShape(new ParaStyle { Align = ParaAlign.Center, LineSpacingPercent = 160 });
        w.CharShape(Body.Sized(13));
        w.Text("서술형 문항");
        w.ExitTable();
        Gap(w, s);

        Tag(w, s.Essay);
        w.Text("다음 현상의 까닭을 <조건>에 맞추어 서술하시오. [4점]");
        w.BreakPara();
        w.BeginTable(2, [boxMm]);
        Tag(w, s.ViewTitle);
        w.Text("<조 건>");
        w.NextCell();
        Tag(w, s.Condition);
        w.Text("∘ 첫째 조건");
        w.BreakPara();
        Tag(w, s.Condition);
        w.Text("∘ 둘째 조건");
        w.ExitTable();
        Tag(w, s.AnswerLine);
        w.Text("∘");
        w.Run("InsertTab");
        w.BreakPara();
        Gap(w, s);

        Tag(w, s.Essay);
        w.Text("다음 물음에 답하시오. [총 6점]");
        w.BreakPara();
        Tag(w, s.EssaySub);
        w.Text("2-1. 첫째 물음 [2점]");
        w.BreakPara();
        Tag(w, s.EssaySub);
        w.Text("2-2. 둘째 물음 [4점]");
        w.BreakPara();

        log("견본 문항");
        // ── 꼬리: 확인 사항 ──
        Tag(w, s.Cont);
        w.BreakPara();
        w.ParaShape(new ParaStyle { Align = ParaAlign.Left });
        w.BeginTable(1, [colMm - 2]);
        w.ParaShape(new ParaStyle { Align = ParaAlign.Left, LineSpacingPercent = 150 });
        w.CharShape(Body.With(bold: true));
        w.Text(d.EmblemPath is null ? "* 확인 사항" : "* 다 풀었으면");
        w.BreakPara();
        w.CharShape(Body);
        w.Text(d.EmblemPath is null
            ? "답안지의 해당란에 필요한 내용을 정확히 기입(표기)했는지 확인하시오."
            : "틀린 문항은 해설을 보고 다시 풀어 보세요. 헷갈리는 개념은 교과서에서 다시 확인하세요.");
        w.ExitTable();
    }

    /// <summary>
    /// 예상문제지 머리: [교표 | 시험 대비 제목·"학년 과목 예상문제" | 반·번호·이름] 한 줄 상자,
    /// 그 아래 정기시험지와 헷갈리지 않도록 안내 한 줄. 그다음부터 2단.
    /// </summary>
    static void PracticeHead(HwpWriter w, FormDesign d, string emblem, string work, Action<string> log)
    {
        var Body = BodyOf(d);
        double bodyMm = d.Page.BodyWidthMm - 2;
        // 한글은 임시 폴더 밖 파일을 넣을 때 보안 확인 창을 띄울 수 있어 작업 폴더로 복사해 넣는다.
        var pic = Path.Combine(work, "emblem" + Path.GetExtension(emblem));
        File.Copy(emblem, pic, overwrite: true);
        const double emblemMm = 19;
        double nameMm = 56;
        w.ParaShape(new ParaStyle { Align = ParaAlign.Center, LineSpacingPercent = 130 });
        w.BeginTable(1, [emblemMm + 6, bodyMm - emblemMm - 6 - nameMm, nameMm]);
        w.ParaShape(new ParaStyle { Align = ParaAlign.Center, LineSpacingPercent = 100 });
        w.Picture(pic, emblemMm, emblemMm);
        w.NextCell();
        w.ParaShape(new ParaStyle { Align = ParaAlign.Center, LineSpacingPercent = 140 });
        w.CharShape(Body.With(bold: true).Sized(11).Colored(Green));
        w.Text("{{제목}}");
        w.BreakPara();
        w.CharShape(Body.With(bold: true).Sized(20));
        w.Text("{{학년}} {{과목}} ");
        w.CharShape(Body.With(bold: true).Sized(20).Colored(Green));
        w.Text("예상문제");
        w.BreakPara();
        w.CharShape(Body.Sized(9.5));
        w.Text("{{학교}}  ·  {{문항수}}문항");
        w.NextCell();
        w.ParaShape(new ParaStyle { Align = ParaAlign.Left, LeftMarginPt = 4, LineSpacingPercent = 190 });
        w.CharShape(Body.Sized(10.5));
        w.Text("(      )반  (      )번");
        w.BreakPara();
        w.Text("이름 (              )");
        w.ExitTable();
        log("교표 머리");
        w.ParaShape(new ParaStyle { Align = ParaAlign.Center, LineSpacingPercent = 160 });
        w.CharShape(Body.Sized(9.5).Colored(Green));
        w.Text("※ 정기시험 대비 연습용 예상문제입니다. 실제 시험지와 문항·배점이 다릅니다.");
        w.BreakPara();
        w.Columns(d.Columns);
        log("다단");
    }

    /// <summary>문단 맨 앞에 스타일 표시를 남긴다. 스타일은 저장 뒤 XML에서 지정한다(<see cref="StyleTags"/>).</summary>
    static void Tag(HwpWriter w, int styleId) => w.Text(StyleTags.Tag(styleId));

    static void Choices(HwpWriter w, int style, string[] lines)
    {
        foreach (var line in lines)
        {
            Tag(w, style);
            var parts = line.Split('\t');
            for (int i = 0; i < parts.Length; i++)
            {
                if (i > 0) w.Run("InsertTab");
                w.Text(parts[i]);
            }
            w.BreakPara();
        }
    }

    /// <summary>문항 사이 빈 줄 2개(학습기가 간격으로 배움).</summary>
    static void Gap(HwpWriter w, StyleIds s)
    {
        Tag(w, s.Cont);
        w.BreakPara();
        Tag(w, s.Cont);
        w.BreakPara();
    }
}
