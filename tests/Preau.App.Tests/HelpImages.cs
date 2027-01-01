using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Preau.App.Desk;
using Preau.App.Exam;
using Preau.Core.Link;
using Preau.Core.Sessions;
using Preau.Core.Settings;
using Preau.Core.Updates;

namespace Preau.App.Tests;

/// <summary>
/// Refait les images de l'aide, en clair et en sombre, avec des données inventées : le bouton à trouver est entouré ou numéroté.
/// À relancer quand un écran change : PREAU_AIDE="$PWD/src/Preau.App/Aide/images" dotnet test tests/Preau.App.Tests --filter HelpImages
/// </summary>
public class HelpImages
{
    private const double Full = 770; // Largeur d'une image dans l'aide, sur toute la feuille ou à côté du texte.
    private const double Half = 400;

    private static readonly string? Folder = Environment.GetEnvironmentVariable("PREAU_AIDE");

    /// <summary>Où poser un numéro, par rapport à ce qu'il montre.</summary>
    private enum Side
    {
        Left,
        Right,
        Above,
        Below,
        Corner,
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Pupil(bool isDark)
    {
        FakePc pc = CreatePc(isDark);
        StudentFlow flow = new(pc, FakePc.Account, new FakeDesk.Clock());
        Picture picture = new(new MainView { DataContext = new MainFlow(pc, flow, management: null, isAdministrator: false, _ => { }) }, 980, 620, isDark);
        Rect page = new(44, 80, 900, 540);
        await flow.RefreshAsync();
        picture.Circle("commencer", new Rect(40, 84, 480, 296), "Commencer un contrôle");
        await flow.LeaveCommand.ExecuteAsync(null);
        picture.Circle("passage", new Rect(44, 80, 892, 410), "Continuer");
        await flow.OpenLookCommand.ExecuteAsync(null);
        picture.Save("preferences", page);
        await flow.OpenCopiesCommand.ExecuteAsync(null);
        picture.Circle("copies", page, "Copier sur une clé", Full);
        CopiesPage copies = (CopiesPage)flow.Page!;
        await copies.DeleteCommand.ExecuteAsync(null);
        await copies.ShowTrashCommand.ExecuteAsync(null);
        picture.Circle("corbeille", page, "Récupérer", Full);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Exam(bool isDark)
    {
        FakeDesk desk = new();
        ExamFlow flow = new(desk, new PreauSettings(), new FakeDesk.Clock(), _ => { });
        Picture picture = new(new ExamView { DataContext = flow }, 1280, 720, isDark);
        Rect message = new(320, 230, 640, 260);
        Rect end = new(430, 90, 800, 550);
        await flow.StartAsync();
        picture.Circle("choix", new Rect(50, 24, 830, 682), "Commencer");
        await flow.BeginCommand.ExecuteAsync(null);
        await flow.RefreshAsync();

        LabelView view = new() { DataContext = flow };
        Picture label = new(view, null, null, isDark);
        label.Save("etiquette", label.Of(view));
        Border around = new() { Padding = new Thickness(24, 16), Child = new LabelView { DataContext = flow } };
        around.Bind(Border.BackgroundProperty, around.GetResourceObservable("Papier"));
        label = new(around, null, null, isDark);
        Rect whole = label.Of(around);
        label.Circle("terminer", whole.WithX(whole.Right - 340).WithWidth(340), "Terminer");
        desk.Battery = 14;
        await flow.RefreshAsync();
        label = new(view = new LabelView { DataContext = flow }, null, null, isDark);
        label.Save("batterie", label.Of(view));
        desk.Battery = null;
        await flow.RefreshAsync();

        desk.Unsaved = "Ma copie.odt";
        await flow.FinishCommand.ExecuteAsync(null);
        picture.Circle("revenir", message, "Revenir");
        desk.Unsaved = null;
        await flow.Message!.PrimaryCommand.ExecuteAsync(null);
        await flow.FinishCommand.ExecuteAsync(null);
        desk.Keys = [FakeDesk.Teacher];
        await flow.RefreshAsync();
        picture.Circle("cle", end, "Copier sur la clé");
        await flow.DeliverCommand.ExecuteAsync(FakeDesk.Teacher);
        picture.Circle("fermer", end, "Fermer la session");

        desk = new();
        desk.Status = desk.Status with { Openings = [new StudentOpening(Student.FirstId, Opening.OfferPrevious, "controle", FakeDesk.Morning)] };
        flow = new(desk, new PreauSettings(), new FakeDesk.Clock(), _ => { });
        picture = new(new ExamView { DataContext = flow }, 1280, 720, isDark);
        await flow.StartAsync();
        picture.Circle("reprendre", message, "Reprendre");
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Management(bool isDark)
    {
        SetupFlowTests.FakeKit kit = new();
        kit.Installed.AddRange(["libreoffice", "lirecouleur", "cartable-fantastique"]);
        FakePc pc = CreatePc(isDark);
        pc.Settings = pc.Settings with { Students = [.. pc.Settings.Students, new Student { Id = "eleve-2", Name = "Alix" }] };
        pc.Reply = pc.Reply with { Update = new UpdateStatus { Checked = FakeDesk.Morning } };
        DeskFlow flow = new(pc, kit, pc.Settings, new FakeDesk.Clock());
        StudentFlow nobody = new(pc, "S-1-5-21-1", new FakeDesk.Clock());
        Picture picture = new(new MainView { DataContext = new MainFlow(pc, nobody, flow, isAdministrator: true, _ => { }) }, 1280, 774, isDark);
        await flow.RefreshAsync();
        picture.Number("gestion", new Rect(0, 0, 1280, 774), ("1 compte à choisir", Side.Left), ("8 aides dans la trousse", Side.Left), ("Modes", Side.Corner), ("Passer en contrôle", Side.Left));
        await flow.OpenStudentsCommand.ExecuteAsync(null);
        picture.Number("gestion-eleves", Page(690), ("Nom de Camille", Side.Above), ("Préférences de Camille", Side.Above), ("Camille", Side.Right), ("Ajouter un élève", Side.Right), ("Retirer Camille", Side.Above));
        await flow.OpenModesCommand.ExecuteAsync(null);
        picture.Number("gestion-modes", Page(774), ("Correcteur, mode Contrôle", Side.Right), ("Changer le mode Maths", Side.Corner), ("Ajouter un mode", Side.Right));
        await flow.OpenKitCommand.ExecuteAsync(null);
        picture.Number("gestion-trousse", new Rect(36, 66, 1214, 708), ("Maths", Side.Right), ("Remplacer Cartable Fantastique", Side.Right), ("Ajouter une aide", Side.Left));
        await flow.OpenSoftwareCommand.ExecuteAsync(null);
        picture.Number("gestion-logiciels", Page(606), ("10 autorisés", Side.Right), ("Toujours bloqués", Side.Right), ("Ajouter un logiciel", Side.Right));
        await flow.OpenInternetCommand.ExecuteAsync(null);
        picture.Save("gestion-internet", Page(480));
        await flow.OpenSettingsCommand.ExecuteAsync(null);
        picture.Number("gestion-reglages", Page(774), ("Reprendre moins longtemps", Side.Left), ("Mises à jour automatiques", Side.Left), ("Affiché", Side.Left), ("Retirer Préau de ce PC", Side.Left));
        await flow.OpenVersionCommand.ExecuteAsync(null);
        picture.Number("gestion-version", Page(610), ("Chercher, Mise à jour", Side.Left), ("Enregistrer, Rapport de panne", Side.Left));
        await flow.OpenCopiesCommand.ExecuteAsync(null);
        Rect wide = new(50, 80, 1212, 604);
        picture.Number("gestion-copies", wide, ("Alix", Side.Right), ("Copier sur une clé", Side.Left), ("Supprimer cette copie", Side.Below));
        CopiesPage copies = (CopiesPage)flow.Page!;
        await copies.DeleteCommand.ExecuteAsync(null);
        await copies.ShowTrashCommand.ExecuteAsync(null);
        picture.Number("gestion-corbeille", wide, ("Récupérer", Side.Left), ("Supprimer définitivement", Side.Below));

        static Rect Page(double bottom) => new(50, 80, 880, bottom - 80);
    }

    /// <summary>L'image sombre montre aussi « Sombre » comme thème choisi.</summary>
    private static FakePc CreatePc(bool isDark)
    {
        FakePc pc = new();
        pc.Settings = pc.Settings with { Appearance = new Appearance { Theme = isDark ? ThemeChoice.Dark : ThemeChoice.Light } };
        return pc;
    }

    /// <summary>Un écran, et par-dessus, ce qui montre où regarder.</summary>
    private sealed class Picture
    {
        private readonly Canvas _marks = new();
        private readonly Window _window;
        private readonly string _suffix;

        /// <param name="width">Null : la taille de l'écran lui-même.</param>
        public Picture(Control screen, double? width, double? height, bool isDark)
        {
            _suffix = isDark ? "-sombre" : "";
            _window = new Window
            {
                Content = new Panel { Children = { screen, _marks } },
                RequestedThemeVariant = isDark ? ThemeVariant.Dark : ThemeVariant.Light,
                SizeToContent = width is null ? SizeToContent.WidthAndHeight : SizeToContent.Manual,
            };
            if (width is not null)
            {
                (_window.Width, _window.Height) = (width.Value, height!.Value);
            }

            _window.Show();
            Draw();
        }

        public Rect Of(Control control) => new Rect(control.Bounds.Size).TransformToAABB(control.TransformToVisual(_window)!.Value);

        /// <summary>Entoure un bouton à la main, en rouge.</summary>
        public void Circle(string name, Rect part, string button, double shown = Half)
        {
            Draw();
            double zoom = part.Width / shown;
            Rect place = Find(button).Inflate(7);
            _marks.Children.Add(new Avalonia.Controls.Shapes.Path
            {
                Data = Geometry.Parse("M9 9C35 3 72 4 95 8C100 28 99 74 95 93C70 98 30 97 5 94C0 74 1 24 6 6C14 2 30 1 44 3"),
                Stretch = Stretch.Fill,
                Stroke = new SolidColorBrush(Color.Parse("#DB3340")),
                StrokeThickness = 5 * zoom,
                StrokeLineCap = PenLineCap.Round,
                Width = place.Width,
                Height = place.Height,
                [Canvas.LeftProperty] = place.X,
                [Canvas.TopProperty] = place.Y,
            });
            Save(name, part, shown);
        }

        /// <summary>Pose 1, 2, 3 à côté de ce dont parle l'aide.</summary>
        public void Number(string name, Rect part, params (string Text, Side Side)[] marks)
        {
            Draw();
            double zoom = part.Width / Full;
            double size = 36 * zoom;
            double away = (size / 2) + 7;
            foreach (((string text, Side side), int index) in marks.Select((m, i) => (m, i)))
            {
                Rect target = Find(text);
                Point center = side switch
                {
                    Side.Left => new(target.X - away, target.Center.Y),
                    Side.Right => new(target.Right + away, target.Center.Y),
                    Side.Above => new(target.Center.X, target.Y - away + 6),
                    Side.Below => new(target.Center.X, target.Bottom + away - 4),
                    _ => target.TopRight,
                };
                _marks.Children.Add(new Border
                {
                    Width = size,
                    Height = size,
                    CornerRadius = new CornerRadius(size),
                    Background = new SolidColorBrush(Color.Parse("#FFE24D")),
                    BorderBrush = new SolidColorBrush(Color.Parse("#17203D")),
                    BorderThickness = new Thickness(2 * zoom),
                    Child = new TextBlock
                    {
                        Text = $"{index + 1}",
                        FontFamily = Fonts.Luciole,
                        FontSize = 19 * zoom,
                        FontWeight = FontWeight.Bold,
                        Foreground = new SolidColorBrush(Color.Parse("#17203D")),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                    },
                    [Canvas.LeftProperty] = center.X - (size / 2),
                    [Canvas.TopProperty] = center.Y - (size / 2),
                });
            }

            Save(name, part);
        }

        public void Save(string name, Rect part, double shown = Full)
        {
            double scale = 1.5 * shown / part.Width; // Net sur un écran fin, sans peser trop lourd.
            _window.SetRenderScaling(scale);
            Draw();
            using Bitmap? frame = _window.CaptureRenderedFrame();
            _marks.Children.Clear();
            Assert.NotNull(frame);
            if (Folder is null)
            {
                return;
            }

            using RenderTargetBitmap cut = new(PixelSize.FromSize(part.Size, scale), new Vector(96 * scale, 96 * scale));
            using (DrawingContext context = cut.CreateDrawingContext())
            {
                context.DrawImage(frame, part * scale, new Rect(part.Size)); // La capture compte en pixels.
            }

            Directory.CreateDirectory(Folder);
            using FileStream file = File.Create(System.IO.Path.Combine(Folder, name + _suffix + ".png"));
            cut.Save(file, new PngBitmapEncoderOptions { CompressionLevel = System.IO.Compression.CompressionLevel.SmallestSize });
        }

        /// <summary>Un bouton par le nom que lit un lecteur d'écran, sinon un texte.</summary>
        private Rect Find(string text)
        {
            Control[] visible = [.. _window.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible)];
            return visible.FirstOrDefault(c => c is Button or TextBox && Name(c) == text) is { } control ? Of(control)
                : visible.OfType<TextBlock>().FirstOrDefault(b => b.Text == text) is { } block ? Of(block).WithWidth(block.TextLayout.Width)
                : throw new InvalidOperationException($"« {text} » n'est plus à l'écran : changer l'aide.");

            static string? Name(Control control) => AutomationProperties.GetName(control) ?? (control as Button)?.Content as string;
        }

        private static void Draw()
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }
}
