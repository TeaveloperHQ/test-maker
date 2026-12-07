using System.Windows;
using TestMaker.Hwp;

namespace TestMaker.App;

/// <summary>시험지를 만들 때마다 암호를 묻는다(두 번 입력해 오타 방지). 암호는 저장하지 않는다.</summary>
public partial class PasswordWindow : Window
{
    public string Password => First.Password;

    /// <param name="practice">예상문제: 시험과 연결된 메모가 든 교사용(원안지)에만 암호를 건다.</param>
    public PasswordWindow(bool practice = false)
    {
        InitializeComponent();
        if (practice)
        {
            Title = "예상문제 교사용 암호";
            Heading.Text = "🔒 교사용(원안지)에 걸 암호";
            Note.Text = "예상문제 교사용(원안지, 한글과 PDF)은 이 암호로만 열립니다. 학생에게 나눠 줄 학생용·정답지는 암호 없이 만듭니다. 암호는 어디에도 저장하지 않으니 꼭 기억하세요.";
        }
        Loaded += (_, _) => First.Focus();
    }

    void Changed(object sender, RoutedEventArgs e)
    {
        string a = First.Password, b = Second.Password;
        Problem.Text =
            a.Length == 0 ? "" :
            a.Length < HwpSession.MinPasswordLength ? $"{HwpSession.MinPasswordLength}자 이상 적으세요." :
            b.Length == 0 ? "" :
            a != b ? "두 칸의 암호가 다릅니다." : "";
        OkButton.IsEnabled = a.Length >= HwpSession.MinPasswordLength && a == b;
    }

    void Ok_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
