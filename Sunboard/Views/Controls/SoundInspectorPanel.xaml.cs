using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace Sunboard.Views.Controls;

public partial class SoundInspectorPanel : UserControl
{
    public SoundInspectorPanel()
    {
        InitializeComponent();
    }

    private void OnNameTextBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && sender is TextBox textBox)
        {
            BindingExpression? expr = textBox.GetBindingExpression(TextBox.TextProperty);
            expr?.UpdateSource();
            Keyboard.ClearFocus();
            e.Handled = true;
        }
    }
}
