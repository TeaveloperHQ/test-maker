using System.Xml.Linq;
using TestMaker.Core.Forms;
using TestMaker.Core.Models;

namespace TestMaker.Tests.Core;

/// <summary>양식 머리의 "시험마다 바뀌는 칸"(제목 줄 숫자·학년)을 자리표시로 바꾸고, 채울 칸 색을 검정으로.</summary>
public sealed class HeadTokensTests
{
    static readonly XNamespace Hp = Hx.Hp;

    static XElement Para(params (int CharPr, string Text)[] runs) =>
        new(Hp + "p", runs.Select(r => new XElement(Hp + "run", new XAttribute("charPrIDRef", r.CharPr), new XElement(Hp + "t", r.Text))));

    [Fact]
    public void Term_title_and_grade_become_tokens_and_filled_fields_turn_black()
    {
        var header = new HeaderInfo(Hx.Load(Path.Combine(AppContext.BaseDirectory, "Fixtures", "school_exam.hwpx"), Hx.HeaderPart));
        int black = 0;
        int blue = header.ColorVariant(black, "#0000FF");

        var title = Para((black, "2026학년도 2학기 0차 정기시험"));
        var badge = Para((black, "중"), (blue, "2"));
        var footer = Para((blue, "2학년 "), (black, "과학"));
        var blackFooter = Para((black, "2학년 "), (blue, "과학"));
        var name = Para((black, "2026년 12월 일 교시      ○○중학교  2학년  (  )반  (  )번"));
        var doc = new XDocument(new XElement(Hp + "sec", title, badge, footer, blackFooter, name));

        FormLearner.AutoTokens(doc, header);

        Assert.Equal("{{학년도}}학년도 {{학기}}학기 {{차수}}차 정기시험", Hx.Text(title));
        Assert.Equal("중{{학년숫자}}", Hx.Text(badge));
        Assert.StartsWith("{{학년숫자}}학년 ", Hx.Text(footer));
        Assert.Equal("{{학년숫자}}학년 {{과목}}", Hx.Text(blackFooter));
        Assert.Equal("{{일시}}      ○○중학교  {{학년숫자}}학년  (  )반  (  )번", Hx.Text(name));

        // 채운 칸은 검정 글씨(원래 파란 글자 모양의 색만 바꾼 것)
        var filled = badge.Elements(Hp + "run").Last();
        int id = int.Parse((string)filled.Attribute("charPrIDRef")!);
        Assert.NotEqual(blue, id);
        Assert.Equal("#000000", (string?)header.CharPr(id)!.Attribute("textColor"));
    }

    [Fact]
    public void Term_parts_come_from_title_or_date()
    {
        var info = new ExamInfo { Title = "2026학년도 2차고사", Grade = "1", Date = "2026.12.16." };
        var t = info.ToTokens(new Exam { Info = info });
        Assert.Equal(("2026", "2", "2", "1"), (t["학년도"], t["학기"], t["차수"], t["학년숫자"]));

        info = new ExamInfo { Title = "1차 지필평가", Grade = "3학년", Date = "2027. 2. 10." };
        t = info.ToTokens(new Exam { Info = info });
        Assert.Equal(("2026", "2", "1", "3"), (t["학년도"], t["학기"], t["차수"], t["학년숫자"]));

        info = new ExamInfo { Title = "2026학년도 1학기 2차", Date = "" };
        Assert.Equal(("2026", "1", "2"), info.TermParts());
    }
}
