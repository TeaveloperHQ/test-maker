using TestMaker.Core.Models;
using TestMaker.Core.Validation;

namespace TestMaker.Tests.Core;

/// <summary>선생님이 정한 학교 출제 규칙(2026-12-07): ㄱㄴㄷ 조합 선택지 순서, 합산형 채점 기준.</summary>
public sealed class SchoolRulesTests
{
    [Theory]
    [InlineData("ㄱ|ㄴ|ㄱ, ㄷ|ㄴ, ㄷ|ㄱ, ㄴ, ㄷ", true)]
    [InlineData("ㄱ|ㄷ|ㄱ, ㄴ|ㄴ, ㄷ|ㄱ, ㄴ, ㄷ", true)]
    [InlineData("ㄱ|ㄱ, ㄷ|ㄱ, ㄴ|ㄷ|ㄴ, ㄷ", false)]   // 길이순 아님
    [InlineData("ㄴ|ㄱ|ㄱ, ㄴ|ㄴ, ㄷ|ㄱ, ㄴ, ㄷ", false)] // 같은 길이에서 ㄱ→ㄴ 순 아님
    [InlineData("가|나|다|라|마", true)]                // 조합 선택지가 아니면 검사하지 않음
    public void Combo_choice_order(string choices, bool ok) =>
        Assert.Equal(ok, SchoolRules.ComboOrderOk(choices.Split('|')));

    [Theory]
    [InlineData("풀이. [채점 기준] A 1점 + B 1점 + C 1점 = 3점", 3, null)]
    [InlineData("[채점 기준] (1) A 1점 + B 1점, (2) C 1점 + D 1점 = 4점", 4, null)]
    [InlineData("[채점 기준] (1) A, B 모두 옳게 쓰면 2점, 하나만 옳으면 1점.", 2, "합산형")]
    [InlineData("[채점 기준] 세 가지를 옳게 쓰면 각 1점.", 3, "합산형")]
    [InlineData("[채점 기준] A 1점 + B 1점 = 3점", 3, "부분점수 합")]
    [InlineData("[채점 기준] A 1점 + B 2점 = 3점", 4, "배점")]
    [InlineData("[채점 기준] 옳게 쓰면 3점", 3, null)]
    [InlineData("채점 기준 없음: 3 N", 3, null)]
    public void Rubric_must_be_additive(string explanation, double points, string? problem)
    {
        var p = SchoolRules.RubricProblem(explanation, points);
        if (problem is null) Assert.Null(p);
        else Assert.Contains(problem, p);
    }

    [Fact]
    public void Validator_warns_on_combo_order_and_choice_rubric()
    {
        var exam = new Exam
        {
            Questions =
            [
                new Question { Stem = "옳은 것은?", Points = 4, Choices = ["ㄱ", "ㄱ, ㄷ", "ㄱ, ㄴ", "ㄷ", "ㄴ, ㄷ"], Answer = [1] },
                new Question { Type = QuestionType.Essay, Stem = "서술하시오.", Points = 2, AnswerText = "답",
                    Explanation = "[채점 기준] 모두 쓰면 2점, 하나만 쓰면 1점" },
            ],
        };
        var issues = ExamValidator.Validate(exam, expectedTotal: null);
        Assert.Contains(issues, i => i.QuestionNumber == 1 && i.Message.Contains("조합 선택지 순서"));
        Assert.Contains(issues, i => i.QuestionNumber == 2 && i.Message.Contains("합산형"));
        Assert.DoesNotContain(issues, i => i.Severity == Severity.Error);
    }
}
