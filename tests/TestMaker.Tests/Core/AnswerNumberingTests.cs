using TestMaker.Core.Forms;
using TestMaker.Core.Models;

namespace TestMaker.Tests.Core;

public sealed class AnswerNumberingTests
{
    static Exam Mixed() => new()
    {
        Questions = [new() { Type = QuestionType.MultipleChoice }, new() { Type = QuestionType.Essay },
                     new() { Type = QuestionType.MultipleChoice }, new() { Type = QuestionType.Essay }],
    };

    [Fact]
    public void Essays_are_numbered_separately_when_the_form_does() =>
        Assert.Equal(["1", "2", "서술형 1", "서술형 2"],
            AnswerNumbering.Of(Mixed(), new EssayProto { NumberFormat = "서술형 {0}> " }).Select(x => x.Label));

    [Theory]
    [InlineData("논술형 ^1>", "논술형 {0}>")]
    [InlineData("서술형 ^2.", "서술형 {0}.")]
    [InlineData("번호 없음", null)]
    public void Printed_number_comes_from_the_numbering_text(string text, string? expected) =>
        Assert.Equal(expected, AnswerNumbering.FormatOf(text));

    [Fact]
    public void Numbers_continue_when_the_form_has_no_essay_numbering() =>
        Assert.Equal(["1", "2", "3", "4"], AnswerNumbering.Of(Mixed(), null).Select(x => x.Label));
}
