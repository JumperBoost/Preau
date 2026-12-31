using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Markup.Xaml;

namespace Preau.App.Exam;

/// <summary>Quelle partie de <see cref="ExamView"/> montrer.</summary>
internal static class PageIs
{
    public static FuncValueConverter<ExamPage, bool> Who { get; } = new(p => p == ExamPage.Who);

    public static FuncValueConverter<ExamPage, bool> Choice { get; } = new(p => p == ExamPage.Choice);

    public static FuncValueConverter<ExamPage, bool> Preparing { get; } = new(p => p == ExamPage.Preparing);

    public static FuncValueConverter<ExamPage, bool> Finish { get; } = new(p => p == ExamPage.Finish);

    /// <summary>La feuille, la règle et les crayons.</summary>
    public static FuncValueConverter<ExamPage, bool> Desk { get; } = new(p => p is ExamPage.Who or ExamPage.Choice or ExamPage.Preparing);
}

internal sealed partial class ExamView : UserControl
{
    public ExamView() => AvaloniaXamlLoader.Load(this);
}
