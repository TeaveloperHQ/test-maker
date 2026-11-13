using System.Windows;
using System.Windows.Controls;
using TestMaker.Core.Bank;
using TestMaker.Core.Models;
using TestMaker.Core.Validation;

namespace TestMaker.App;

/// <summary>
/// ④ 문항 고치기 — 글을 직접 고치거나 Claude에게 요청해 고쳐 받는다. 오른쪽 미리보기로 확인하고 [저장].
/// 배점은 ④에서 따로 고치므로 여기서는 건드리지 않는다.
/// </summary>
public partial class QuestionEditWindow : Window
{
    /// <summary>Claude에게 고쳐 받기(지금 문항, 요청, 진행 표시) → 고친 문항. 없으면 단추를 감춘다.</summary>
    public delegate Task<Question> Reviser(Question current, string request, Action<string> log, CancellationToken ct);

    readonly Reviser? revise;
    /// <summary>칸에 없는 것(그림, 소문항, 단원 등)은 이 문항에서 가져온다. Claude가 고치면 그 결과로 바뀐다.</summary>
    Question basis;
    bool filling;
    CancellationTokenSource? cts;

    /// <summary>[저장]을 누르면 고친 문항(그림 경로는 받은 그대로).</summary>
    public Question? Result { get; private set; }

    public QuestionEditWindow(string title, Question question, Reviser? revise)
    {
        InitializeComponent();
        TitleText.Text = $"고치기 · {title}";
        this.revise = revise;
        basis = QuestionBank.Clone(question);
        if (revise is null)
        {
            ReviseButton.IsEnabled = false;
            RequestBox.IsEnabled = false;
            ReviseButton.ToolTip = "Claude Code를 찾지 못했습니다(글은 직접 고칠 수 있습니다).";
        }
        Fill(basis);
    }

    static string Lines(IEnumerable<string>? lines) => lines is null ? "" : string.Join("\n", lines);

    static List<string> LinesOf(string text) =>
        text.Replace("\r", "").Split('\n').Select(s => s.Trim()).Where(s => s.Length > 0).ToList();

    /// <summary>문항을 칸에 채운다(처음, 그리고 Claude가 고쳐 왔을 때).</summary>
    void Fill(Question q)
    {
        filling = true;
        try
        {
            bool mc = q.Type == QuestionType.MultipleChoice;
            StemBox.Text = q.Stem;
            PassageBox.Text = Lines(q.Passage?.Lines);
            StemAfterBox.Text = q.StemAfter ?? "";
            BoxBox.Text = Lines(q.Box?.Lines);
            ConditionsBox.Text = Lines(q.Conditions?.Lines);
            ChoicesBox.Text = Lines(q.Choices);
            AnswerLabel.Text = mc ? "정답 번호 (여럿이면 1, 3)" : "모범 답안";
            AnswerBox.Text = mc ? string.Join(", ", q.Answer) : q.AnswerText ?? "";
            ExplanationBox.Text = q.Explanation ?? "";

            // 없는 칸은 감춘다(선택형의 <조 건>, 서술형의 선택지 등). 자료 상자·이어지는 발문·<보기>는 비어 있어도 보인다(새로 넣을 수 있게).
            ChoicesPanel.Visibility = mc || q.Choices.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            ConditionsPanel.Visibility = q.Type == QuestionType.Essay || q.Conditions is not null ? Visibility.Visible : Visibility.Collapsed;
            SubNote.Visibility = q.SubQuestions.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        finally { filling = false; }
        UpdatePreview();
    }

    /// <summary>칸의 내용으로 문항을 만든다(칸에 없는 것은 basis 그대로).</summary>
    Question Build()
    {
        var q = QuestionBank.Clone(basis);
        q.Stem = StemBox.Text.Trim();
        var passage = LinesOf(PassageBox.Text);
        q.Passage = passage.Count == 0 ? null : new BoxContent { Title = basis.Passage?.Title ?? "", Lines = passage };
        q.StemAfter = StemAfterBox.Text.Trim() is { Length: > 0 } after ? after : null;
        var box = LinesOf(BoxBox.Text);
        q.Box = box.Count == 0 ? null : new BoxContent { Title = basis.Box?.Title ?? "<보기>", Lines = box };
        var cond = LinesOf(ConditionsBox.Text);
        q.Conditions = cond.Count == 0 ? null : new BoxContent { Title = basis.Conditions?.Title ?? "<조 건>", Lines = cond };
        if (ChoicesPanel.Visibility == Visibility.Visible) q.Choices = LinesOf(ChoicesBox.Text);
        if (q.Type == QuestionType.MultipleChoice)
            q.Answer = AnswerBox.Text.Split([',', ' ', '·', '/'], StringSplitOptions.RemoveEmptyEntries)
                .Select(s => int.TryParse(s.Trim().Trim('①', '②', '③', '④', '⑤'), out var n) ? n : CircledToInt(s.Trim()))
                .Where(n => n > 0).ToList();
        else q.AnswerText = AnswerBox.Text.Trim() is { Length: > 0 } a ? a : null;
        q.Explanation = ExplanationBox.Text.Trim() is { Length: > 0 } ex ? ex : null;
        return q;
    }

    static int CircledToInt(string s) => s.Length == 1 && s[0] is >= '①' and <= '⑩' ? s[0] - '①' + 1 : 0;

    void Field_Changed(object sender, TextChangedEventArgs e)
    {
        if (!filling && IsInitialized) UpdatePreview();
    }

    void UpdatePreview()
    {
        var q = Build();
        PreviewTop.Text = Preview.Plain(q.Stem);
        PreviewImage.Source = q.Image is { Path.Length: > 0 } img ? Preview.LoadImage(img.Path, decodeWidth: 900) : null;
        PreviewBody.Text = Preview.Body(q);
        PreviewAnswer.Text = Preview.Answer(q);
        var errors = Problems(q);
        ProblemText.Text = errors.Count == 0 ? "" : string.Join("\n", errors);
        SaveButton.IsEnabled = errors.Count == 0 && cts is null;
    }

    static List<string> Problems(Question q)
    {
        var copy = QuestionBank.Clone(q);
        if (copy.Points <= 0 && copy.SubQuestions.Count == 0) copy.Points = 1;   // 배점은 여기서 보지 않는다
        return ExamValidator.Validate(new Exam { Questions = [copy] }, expectedTotal: null)
            .Where(i => i.Severity == Severity.Error).Select(i => i.Message).ToList();
    }

    async void Revise_Click(object sender, RoutedEventArgs e)
    {
        if (revise is null || cts is not null) return;
        var request = RequestBox.Text.Trim();
        if (request.Length == 0) { RequestBox.Focus(); WorkingPanel.Visibility = Visibility.Visible; WorkingText.Text = "무엇을 바꿀지 적어 주세요."; return; }
        cts = new CancellationTokenSource();
        SetWorking(true, "Claude가 고치는 중… (1~3분)");
        try
        {
            // 직접 고친 것도 반영한 채로 보낸다.
            var revised = await revise(Build(), request, m => Dispatcher.Invoke(() => WorkingText.Text = m), cts.Token);
            basis = revised;
            Fill(revised);
            SetWorking(false, "고쳤습니다. 오른쪽에서 확인하고 [저장]하세요(마음에 안 들면 다시 요청하거나 [취소]).");
        }
        catch (OperationCanceledException) { SetWorking(false, "멈췄습니다."); }
        catch (Exception ex) when (ex is InvalidOperationException or System.IO.IOException or System.Text.Json.JsonException)
        {
            SetWorking(false, ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            SetWorking(false, "작업 폴더의 파일을 고치지 못했습니다(OneDrive가 동기화 중이거나 다른 프로그램이 열고 있을 수 있음). 잠시 뒤 다시 해 보세요. — " + ex.Message);
        }
        finally
        {
            cts?.Dispose();
            cts = null;
            UpdatePreview();
        }
    }

    void SetWorking(bool working, string message)
    {
        WorkingPanel.Visibility = Visibility.Visible;
        WorkingText.Text = message;
        ReviseButton.IsEnabled = !working && revise is not null;
        Fields.IsEnabled = !working;
        SaveButton.IsEnabled = !working;
    }

    void Stop_Click(object sender, RoutedEventArgs e) => cts?.Cancel();

    void Save_Click(object sender, RoutedEventArgs e)
    {
        var q = Build();
        if (Problems(q) is { Count: > 0 } errors) { ProblemText.Text = string.Join("\n", errors); return; }
        Result = q;
        DialogResult = true;
    }

    void Cancel_Click(object sender, RoutedEventArgs e)
    {
        cts?.Cancel();
        DialogResult = false;
    }
}
