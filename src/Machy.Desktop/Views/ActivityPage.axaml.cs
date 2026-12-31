using Avalonia.Controls;

namespace Machy.Desktop.Views;

public partial class ActivityPage : UserControl
{
    public ActivityPage() => this.LoadOnFirstShow(() => InitializeComponent());
}
