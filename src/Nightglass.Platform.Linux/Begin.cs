using Nightglass.Core.Infrastructure;
namespace Nightglass.Platform.Linux;

public static class Begin
{
    /// <summary>The first thing each of the Linux programs does.</summary>
    public static AppPaths Here()
    {
        (Machine.Linux, Machine.DriveOf) = (true, Drives.Of);
        // A new user does not have these yet, and .NET then leaves their paths empty.
        const Environment.SpecialFolderOption make = Environment.SpecialFolderOption.Create;
        foreach (var f in new[] { Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyMusic }) Environment.GetFolderPath(f, make);
        Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));
        return AppPaths.ForCurrentUser();
    }
}
