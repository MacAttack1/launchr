using Nightglass.Core.Infrastructure;
namespace Nightglass.Core.Updates;

public enum UpdateState { NotChecked, Checking, UpToDate, Downloading, Ready, Failed, Unavailable }

/// <param name="Version">The newer version, or the running one when up to date.</param>
/// <param name="Message">Why it failed.</param>
public sealed record UpdateStatus(UpdateState State, string? Version = null, string? Notes = null, DateTimeOffset? Checked = null, string? Message = null, double Progress = 0);

/// <summary>
/// The only link between the launcher and the update part of the service: two marker files that say "do not update by
/// yourself" and "look now". They carry no data, so an ordinary program can at worst switch updates off or cause a check.
/// The service writes its status and downloads where only administrators can write.
/// </summary>
public sealed class UpdateFiles(string shared, string protectedFolder)
{
    public static UpdateFiles ForThisDevice() => new(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), Product.Name, "updates"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Product.Name + " Update"));

    string Off => Path.Combine(shared, "off");
    string Now => Path.Combine(shared, "check-now");
    public string Folder => protectedFolder;
    public string StatusFile => Path.Combine(protectedFolder, "status.json");
    public string Previous => Path.Combine(protectedFolder, "previous");

    public UpdateStatus Status { get => JsonStore.Load(StatusFile, () => new UpdateStatus(UpdateState.NotChecked)); set => JsonStore.Save(StatusFile, value); }

    public bool Automatic
    {
        get => !File.Exists(Off);
        set { if (value) File.Delete(Off); else Mark(Off); }
    }
    public void RequestCheck() => Mark(Now);
    public bool CheckRequested => File.Exists(Now);
    public void ClearRequest() => File.Delete(Now);
    void Mark(string file) { Directory.CreateDirectory(shared); File.WriteAllBytes(file, []); }
}
