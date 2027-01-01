using System.IO.Compression;
using Preau.Core.Copies;

namespace Preau.Core.Tests;

public sealed class CopyTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2027, 1, 5, 10, 4, 0, TimeSpan.FromHours(1));

    private readonly TemporaryFolder _folder = new();
    private readonly WorkFolder _work;
    private readonly CopyVault _vault;
    private readonly string _session;

    public CopyTests()
    {
        string blank = _folder.Write("vierge.odt", "feuille vierge");
        _work = new WorkFolder(_folder.Sub("travail"), blank);
        _vault = new CopyVault(_folder.Sub("copies"));
        _session = _vault.Create(new CopyRecord { Start = Start, ModeName = "Contrôle" });
    }

    public void Dispose() => _folder.Dispose();

    private string Kept(string name) => Path.Combine(_vault.FilesPath(_session), name);

    [Fact]
    public void Blank_sheets_locks_and_shortcuts_are_not_work()
    {
        _work.EnsureBlankSheet("Ma copie.odt");
        _folder.Write("travail/.~lock.Ma copie.odt#", "x");
        _folder.Write("travail/raccourci.lnk", "x");
        Assert.Empty(_work.ListWork());

        _folder.Write("travail/Ma copie.odt", "du texte");
        Assert.Equal("Ma copie.odt", Assert.Single(_work.ListWork()).RelativePath);
    }

    [Fact]
    public void Shortcuts_of_the_mode_come_and_go_without_being_work()
    {
        string calculator = Path.Combine(_work.Path, "Calculatrice.lnk");
        _work.SetShortcut("Calculatrice", [1]);
        _work.SetShortcut("Le/mot", [1]);
        Assert.Empty(_work.ListWork());
        Assert.Equal(2, Directory.GetFiles(_work.Path).Length);

        _work.SetShortcut("Calculatrice", null);
        _work.SetShortcut("Absent", null);
        Assert.False(File.Exists(calculator));

        _work.Clear(_vault, _session);
        Assert.Empty(Directory.GetFiles(_work.Path));
    }

    [Fact]
    public void A_blank_sheet_never_replaces_work()
    {
        _folder.Write("travail/Ma copie.odt", "du texte");
        _work.EnsureBlankSheet("Ma copie.odt");
        Assert.Equal("du texte", File.ReadAllText(Path.Combine(_work.Path, "Ma copie.odt")));
    }

    [Fact]
    public void Only_changes_are_copied()
    {
        string file = _folder.Write("travail/dossier/a.odt", "un");
        Assert.Equal(1, _vault.Save(_session, _work));
        Assert.Equal(0, _vault.Save(_session, _work));

        File.WriteAllText(file, "deux !");
        Assert.Equal(1, _vault.Save(_session, _work));
        Assert.Equal("deux !", File.ReadAllText(Kept(Path.Combine("dossier", "a.odt"))));
    }

    [Fact]
    public void A_file_open_in_another_program_is_copied()
    {
        string file = _folder.Write("travail/a.odt", "un");
        using FileStream open = new(file, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
        Assert.Equal(1, _vault.Save(_session, _work));
    }

    [Fact]
    public void Clearing_refuses_to_lose_work()
    {
        string file = _folder.Write("travail/a/b/c/d/e/f/g/h/i/j/profond.odt", "un");
        Assert.Throws<InvalidOperationException>(() => _work.Clear(_vault, _session));
        Assert.True(File.Exists(file));

        _vault.Save(_session, _work);
        _work.Clear(_vault, _session);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_work.Path));
    }

    [Fact]
    public void Clearing_detects_a_copy_with_the_same_date_and_size_but_another_content()
    {
        string file = _folder.Write("travail/a.odt", "aaaa");
        _vault.Save(_session, _work);
        DateTime date = File.GetLastWriteTimeUtc(file);
        File.WriteAllText(file, "bbbb");
        File.SetLastWriteTimeUtc(file, date);
        Assert.Throws<InvalidOperationException>(() => _work.Clear(_vault, _session));
    }

    [Fact]
    public void Links_are_neither_followed_nor_emptied()
    {
        string outside = _folder.Write("ailleurs/secret.odt", "secret");
        Directory.CreateSymbolicLink(Path.Combine(_work.Path, "lien"), Path.GetDirectoryName(outside)!);
        File.CreateSymbolicLink(Path.Combine(_work.Path, "secret.odt"), outside);
        Assert.Empty(_work.ListWork());
        _work.Clear(_vault, _session);
        Assert.True(File.Exists(outside));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_work.Path));
    }

    [Fact]
    public void A_copy_can_be_taken_back_without_overwriting()
    {
        _folder.Write("travail/Ma copie.odt", "avant");
        _folder.Write("travail/pareil.odt", "pareil");
        _vault.Save(_session, _work);
        _folder.Write("travail/Ma copie.odt", "après");

        Assert.Equal(1, _vault.Restore(_session, _work));
        Assert.Equal("après", File.ReadAllText(Path.Combine(_work.Path, "Ma copie.odt")));
        Assert.Equal("avant", File.ReadAllText(Path.Combine(_work.Path, "Ma copie (précédente).odt")));
    }

    [Fact]
    public void A_copy_taken_back_replaces_the_blank_sheet()
    {
        _folder.Write("travail/Ma copie.odt", "avant");
        _vault.Save(_session, _work);
        _work.Clear(_vault, _session);
        _work.EnsureBlankSheet("Ma copie.odt");

        _vault.Restore(_session, _work);
        Assert.Equal("avant", File.ReadAllText(Path.Combine(_work.Path, "Ma copie.odt")));
    }

    [Fact]
    public void Two_sessions_in_the_same_minute_stay_apart()
    {
        string other = _vault.Create(new CopyRecord { Start = Start, ModeName = "Maths" });
        Assert.Equal("2027-01-05 10h04", _session);
        Assert.Equal("2027-01-05 10h04 (2)", other);
        Assert.Equal(2, _vault.List().Count);
    }

    [Theory]
    [InlineData("..")]
    [InlineData("../x")]
    [InlineData(@"..\x")]
    [InlineData("")]
    public void A_copy_folder_cannot_leave_the_vault(string name) => Assert.Throws<ArgumentException>(() => _vault.FilesPath(name));

    [Fact]
    public void Delivery_writes_one_folder_and_leaves_the_rest_alone()
    {
        string key = _folder.Sub("cle");
        _folder.Write("cle/autre élève.odt", "à ne pas toucher");
        _folder.Write("travail/Ma copie.odt", "du texte");

        DeliveryResult result = KeyDelivery.Deliver(key, "Camille Martin", Start, _work.ListWork());
        Assert.True(result.Succeeded);
        Assert.Equal("Camille Martin - 2027-01-05 10h04", result.Folder);
        Assert.Equal("du texte", File.ReadAllText(Path.Combine(key, result.Folder!, "Ma copie.odt")));
        Assert.Equal(2, Directory.EnumerateFileSystemEntries(key).Count());
        Assert.Equal("à ne pas toucher", File.ReadAllText(Path.Combine(key, "autre élève.odt")));
    }

    [Fact]
    public void Delivery_explains_problems()
    {
        _folder.Write("travail/a.odt", "x");
        Assert.Equal(DeliveryProblem.NothingToDeliver, KeyDelivery.Deliver(_folder.Path, "A", Start, []).Problem);
        Assert.Equal(DeliveryProblem.KeyRemoved, KeyDelivery.Explain(new IOException(), Path.Combine(_folder.Path, "absente")));
        Assert.Equal(DeliveryProblem.KeyFull, KeyDelivery.Explain(new IOException("", unchecked((int)0x80070070)), _folder.Path));
        Assert.Equal(DeliveryProblem.KeyProtected, KeyDelivery.Explain(new IOException("", unchecked((int)0x80070013)), _folder.Path));
        Assert.Equal(DeliveryProblem.KeyProtected, KeyDelivery.Explain(new UnauthorizedAccessException(), _folder.Path));
        Assert.Equal(DeliveryProblem.Unknown, KeyDelivery.Explain(new IOException("", unchecked((int)0x80070001)), _folder.Path));
    }

    [Fact]
    public void Media_hash_matches_for_large_and_empty_files()
    {
        string file = Path.Combine(_folder.Path, "gros.bin");
        foreach (int size in new[] { 0, 1, 4096, 1 << 20, (1 << 20) + 7, 3_000_000 })
        {
            File.WriteAllBytes(file, Enumerable.Range(0, size).Select(i => (byte)(i * 31)).ToArray());
            Assert.Equal(FileHash.Compute(file), FileHash.ComputeFromMedia(file));
        }
    }

    [Fact]
    public void A_subject_copied_from_a_key_is_kept_but_not_handed_in()
    {
        string subject = _folder.Write("travail/Sujet.pdf", "sujet");
        File.SetLastWriteTimeUtc(subject, Start.UtcDateTime.AddDays(-1));
        string copy = _folder.Write("travail/Ma copie.odt", "du texte");
        File.SetLastWriteTimeUtc(copy, Start.UtcDateTime.AddMinutes(20));

        Assert.Equal(2, _work.ListWork().Count);
        Assert.Equal("Ma copie.odt", Assert.Single(_work.ListEditedSince(Start)).RelativePath);
    }

    [Fact]
    public void Work_saved_in_another_folder_is_kept_then_cleared()
    {
        string documents = _folder.Sub("documents");
        WorkFolder work = new(_work.Path, Path.Combine(_folder.Path, "vierge.odt"), new ExtraFolder(documents, "Dossier Documents"));
        _folder.Write("documents/perdu.odt", "retrouvé");
        Assert.Throws<InvalidOperationException>(() => work.Clear(_vault, _session));

        _vault.Save(_session, work);
        Assert.Equal("retrouvé", File.ReadAllText(Kept(Path.Combine("Dossier Documents", "perdu.odt"))));
        work.Clear(_vault, _session);
        Assert.Empty(Directory.EnumerateFileSystemEntries(documents));
    }

    [Fact]
    public void After_a_power_cut_a_file_saved_elsewhere_comes_back_at_the_same_place()
    {
        string documents = _folder.Sub("compte/Documents");
        _folder.Write("compte/NTUSER.DAT", "à Windows");
        _folder.Write("compte/Documents/redaction.odt", "le début");
        WorkFolder work = WorkFolder.OfAccount(Path.Combine(_folder.Path, "compte"), Path.Combine(_folder.Path, "vierge.odt"));
        _vault.Save(_session, work);

        Assert.Equal(0, _vault.RestoreMissing(_session, work));
        File.Delete(Path.Combine(documents, "redaction.odt"));
        Assert.Equal(1, _vault.RestoreMissing(_session, work));
        Assert.Equal("le début", File.ReadAllText(Path.Combine(documents, "redaction.odt")));
        Assert.Equal(Path.Combine("Dans Documents", "redaction.odt"), Assert.Single(work.ListWork()).RelativePath);

        File.WriteAllText(Path.Combine(documents, "redaction.odt"), "la suite");
        _vault.Save(_session, work);
        Assert.True(_vault.Contains(_session, work));
        work.Clear(_vault, _session);
        Assert.Empty(work.ListWork());
        Assert.True(File.Exists(Path.Combine(_folder.Path, "compte", "NTUSER.DAT")));
    }

    [Fact]
    public void A_file_left_anywhere_in_the_account_is_found()
    {
        string account = _folder.Sub("compte");
        string[] places = ["Desktop", "Documents", "Downloads", "Pictures", "Music", "Videos", ""];
        foreach (string place in places)
        {
            _folder.Write(Path.Combine("compte", place, "a.odt"), "texte");
        }

        WorkFolder work = WorkFolder.OfAccount(account, Path.Combine(_folder.Path, "vierge.odt"));
        Assert.Equal(places.Length, work.ListWork().Select(f => f.RelativePath).Distinct().Count());
        _vault.Save(_session, work);
        work.Clear(_vault, _session);
        Assert.Empty(work.ListWork());
    }

    [Fact]
    public void A_folder_replaced_by_a_link_gives_access_to_nothing()
    {
        string secret = _folder.Write("autre/secret.odt", "à quelqu'un d'autre");
        string account = _folder.Sub("compte");
        _folder.Write("compte/Desktop/dossier/a.odt", "un");
        WorkFolder work = WorkFolder.OfAccount(account, Path.Combine(_folder.Path, "vierge.odt"));
        _vault.Save(_session, work);

        Directory.CreateSymbolicLink(Path.Combine(account, "Documents"), Path.GetDirectoryName(secret)!);
        Directory.Delete(Path.Combine(work.Path, "dossier"), recursive: true);
        Directory.CreateSymbolicLink(Path.Combine(work.Path, "dossier"), Path.GetDirectoryName(secret)!);

        Assert.Empty(work.ListWork());
        Assert.Throws<IOException>(() => _vault.RestoreMissing(_session, work));
        work.Clear(_vault, _session);
        Assert.Equal(["secret.odt"], Directory.EnumerateFiles(Path.GetDirectoryName(secret)!).Select(Path.GetFileName));
    }

    [Fact]
    public void Everything_in_the_account_is_touched_in_the_name_of_the_pupil()
    {
        int depth = 0, uses = 0;
        WorkFolder work = new(_work.Path, Path.Combine(_folder.Path, "vierge.odt"))
        {
            AsOwner = action =>
            {
                Assert.Equal(0, depth++);
                uses++;
                action();
                depth--;
            },
        };
        _folder.Write("travail/a.odt", "un");
        _vault.Save(_session, work);
        Assert.Equal(2, uses); // La liste, puis l'ouverture du fichier.
        File.Delete(Path.Combine(work.Path, "a.odt"));
        _vault.RestoreMissing(_session, work);
        Assert.Equal(4, uses); // La liste, puis l'écriture.
        work.Clear(_vault, _session);
        Assert.Equal(8, uses); // Deux listes, la comparaison, puis l'effacement.
    }

    [Fact]
    public void A_document_cut_in_the_middle_never_replaces_the_good_copy()
    {
        string sheet = Path.Combine(_work.Path, "Ma copie.odt");
        Directory.CreateDirectory(_work.Path);
        using (ZipArchive archive = ZipFile.Open(sheet, ZipArchiveMode.Create))
        {
            using StreamWriter content = new(archive.CreateEntry("content.xml").Open());
            content.Write(string.Concat(Enumerable.Range(0, 5000)));
        }

        _vault.Save(_session, _work);
        byte[] good = File.ReadAllBytes(sheet);
        Assert.False(_work.IsDamaged(_work.ListWork()[0]));

        // La coupure laisse un début correct et une fin vide, ou un fichier trop court.
        foreach (byte[] left in new[] { [.. good[..(good.Length / 2)], .. new byte[good.Length - (good.Length / 2)]], good[..(good.Length / 2)] })
        {
            File.WriteAllBytes(sheet, left);
            Assert.Equal(1, _vault.RestoreMissing(_session, _work));
            Assert.Equal(good, File.ReadAllBytes(sheet));
        }
    }

    [Fact]
    public void An_older_version_left_by_a_power_cut_does_not_replace_the_newer_copy()
    {
        string sheet = _folder.Write("travail/Ma copie.odt", "la suite");
        _vault.Save(_session, _work);
        File.WriteAllText(sheet, "le début");
        File.SetLastWriteTimeUtc(sheet, DateTime.UtcNow.AddMinutes(-5));

        Assert.Equal(1, _vault.RestoreMissing(_session, _work));
        Assert.Equal("la suite", File.ReadAllText(sheet));
    }

    [Fact]
    public void A_file_that_cannot_be_read_does_not_stop_the_others()
    {
        string locked = _folder.Write("travail/a carte.mm", "retenue");
        _folder.Write("travail/Ma copie.odt", "du texte");
        WorkFolder work = new(_work.Path, Path.Combine(_folder.Path, "vierge.odt"));
        using (new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Throws<IOException>(() => _vault.Save(_session, work));
        }

        Assert.Equal("du texte", File.ReadAllText(Kept("Ma copie.odt")));
        Assert.False(File.Exists(Kept("a carte.mm")));
    }

    [Fact]
    public void A_file_changed_without_a_new_date_is_copied_when_forced()
    {
        string file = _folder.Write("travail/a.odt", "aaaa");
        _vault.Save(_session, _work);
        DateTime date = File.GetLastWriteTimeUtc(file);
        File.WriteAllText(file, "bbbb");
        File.SetLastWriteTimeUtc(file, date);

        Assert.Equal(0, _vault.Save(_session, _work));
        Assert.False(_vault.Contains(_session, _work));
        _vault.Save(_session, _work, isForced: true);
        Assert.True(_vault.Contains(_session, _work));
    }

    [Fact]
    public void A_wrong_file_on_the_key_is_written_again()
    {
        string file = _folder.Write("travail/Ma copie.odt", "du texte");
        string key = _folder.Sub("cle");
        string onKey = Path.Combine(key, KeyDelivery.Deliver(key, "Camille", Start, _work.ListWork()).Folder!, "Ma copie.odt");
        File.WriteAllBytes(onKey, new byte[new FileInfo(file).Length]);
        File.SetLastWriteTimeUtc(onKey, File.GetLastWriteTimeUtc(file));

        Assert.True(KeyDelivery.Deliver(key, "Camille", Start, _work.ListWork()).Succeeded);
        Assert.Equal("du texte", File.ReadAllText(onKey));
    }

    [Fact]
    public void The_daily_trial_leaves_nothing_behind()
    {
        CopyVault apart = new(_folder.Sub("essai"));
        Assert.True(CopyTrial.Run(apart, _work, Start));
        Assert.Empty(_work.ListWork());
        Assert.Empty(apart.List());
        Assert.Single(_vault.List());
    }

    [Fact]
    public void A_read_only_file_is_cleared_too()
    {
        string file = _folder.Write("travail/sujet/lecture.pdf", "sujet");
        File.SetAttributes(file, FileAttributes.ReadOnly);
        _vault.Save(_session, _work);
        _work.Clear(_vault, _session);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_work.Path));
    }

    [Theory]
    [InlineData("Camille Martin", "Camille Martin")]
    [InlineData(" a/b\\c:  d?. ", "a b c d")]
    [InlineData("con", "Copie")]
    [InlineData("LPT1.odt", "Copie")]
    [InlineData("...", "Copie")]
    [InlineData("", "Copie")]
    public void Names_are_accepted_by_windows(string text, string expected) => Assert.Equal(expected, SafeName.From(text, "Copie"));

}
