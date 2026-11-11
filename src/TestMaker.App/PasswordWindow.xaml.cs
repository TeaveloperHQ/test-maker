using System.Windows;
using TestMaker.Hwp;

namespace TestMaker.App;

/// <summary>시험지를 만들 때마다 암호를 묻는다(두 번 입력해 오타 방지). 암호는 저장하지 않는다.</summary>
public partial class PasswordWindow : Window
{
    public string Password => First.Password;

    public PasswordWindow()
    {
        InitializeComponent();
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
