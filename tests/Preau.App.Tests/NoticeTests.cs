using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Preau.Core.Checks;
using Preau.Core.Link;
using Preau.Core.Sessions;

namespace Preau.App.Tests;

public sealed class NoticeTests
{
    [AvaloniaTheory]
    [InlineData(ExamPhase.Working, true)]
    [InlineData(ExamPhase.Idle, false)]
    [InlineData(null, true)] // Le service redémarre : le contrôle est peut-être encore ouvert.
    public void The_exam_notice_leaves_with_the_exam(ExamPhase? phase, bool stays)
    {
        Reply status = new() { Ok = true, Exam = phase is { } value ? new ExamStatus { Phase = value } : null };
        Window notice = PreauWindow.CreateNotice(ProblemNotice.ExamOpen, () => { });
        notice.Show();

        notice.CloseAfterExam(() => Task.FromResult(status));

        Assert.Equal(stays, notice.IsVisible);
        notice.Close();
    }
}
