using Avalonia.Controls;

namespace Preau.App.Notice;

internal sealed partial class NoticeView : UserControl
{
    public NoticeView() => InitializeComponent();

    /// <summary>« Ouvrir Gestion » donne vrai, « Plus tard » donne faux.</summary>
    public NoticeView(Action<bool> answer)
        : this()
    {
        Manage.Click += (_, _) => answer(true);
        Later.Click += (_, _) => answer(false);
    }
}
