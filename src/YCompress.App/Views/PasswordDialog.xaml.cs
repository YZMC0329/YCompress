using System.Windows;

namespace YCompress.Views;

public partial class PasswordDialog : Window
{
    public PasswordDialog(string message, Window? owner = null)
    {
        InitializeComponent();
        MessageText.Text = message;

        if (owner != null && !ReferenceEquals(owner, this))
            Owner = owner;

        Loaded += (_, _) => PasswordBox.Focus();
    }

    public string Password { get; private set; } = "";

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(PasswordBox.Password))
        {
            ErrorText.Text = "请输入密码。";
            ErrorText.Visibility = Visibility.Visible;
            PasswordBox.Focus();
            return;
        }

        Password = PasswordBox.Password;
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
