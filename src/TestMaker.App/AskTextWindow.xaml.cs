using System.Windows;

namespace TestMaker.App;

/// <summary>한 줄 물어보기(비워 둬도 되는 칸). [확인]이면 <see cref="Answer"/>에 적은 글.</summary>
public partial class AskTextWindow : Window
{
    public string Answer => AnswerBox.Text.Trim();

    public AskTextWindow(string title, string head, string body, string ok, string? example = null)
    {
        InitializeComponent();
        Title = title;
        HeadText.Text = head;
        BodyText.Text = body;
        OkButton.Content = ok;
        AnswerBox.ToolTip = example;
        Loaded += (_, _) => AnswerBox.Focus();
    }

    void Ok_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
