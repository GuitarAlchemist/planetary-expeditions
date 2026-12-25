using System.Diagnostics;
using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Explicit local handoff to Chrome; this application never captures, selects a TV or starts streaming.</summary>
internal static class CastEntry
{
    public const string Variable="PLANETARY_CAST";
    internal const string DirectoryName="cast";
    internal const string PageName="cast-tab.html";
    internal static bool Enabled(string? flag,bool hidden)=>flag=="1"&&!hidden;
    internal static bool CanOpen(bool enabled,bool focused,bool quit,bool wheel)=>enabled&&focused&&!quit&&!wheel;
    internal static bool BadgeVisible(bool enabled,bool telescope,bool wheel,bool moon,bool quit,int width,int height)
        =>enabled&&!telescope&&!wheel&&!moon&&!quit&&LocationPopover.Fits(width,height)&&RealText.Active is not null;
    internal static HudRect Badge(int width)=>new(width-231,201,222,35);

    internal static ProcessStartInfo Plan(string chrome,string outputDirectory,bool french)
    {
        if(!Path.GetFileName(chrome).Equals("chrome.exe",StringComparison.OrdinalIgnoreCase)||!Path.IsPathFullyQualified(chrome)||!File.Exists(chrome))
            throw new InvalidDataException("Google Chrome executable unavailable.");
        var directory=Path.Combine(Path.GetFullPath(outputDirectory),DirectoryName);
        var page=Path.Combine(directory,PageName);
        if(!File.Exists(page)||!File.Exists(Path.Combine(directory,"cast-tab.js")))throw new InvalidDataException("Local cast page not installed.");
        var uri=new Uri(page).AbsoluteUri+"?lang="+(french?"fr":"en");
        var plan=new ProcessStartInfo(chrome){UseShellExecute=false};
        plan.ArgumentList.Add("--new-window");
        plan.ArgumentList.Add(uri);
        return plan;
    }

    internal static string? FindChrome()
    {
        if(!OperatingSystem.IsWindows())return null;
        return new[]{Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86,Environment.SpecialFolder.LocalApplicationData}
            .Select(folder=>Environment.GetFolderPath(folder))
            .Where(folder=>!string.IsNullOrWhiteSpace(folder))
            .Select(folder=>Path.Combine(folder,"Google","Chrome","Application","chrome.exe"))
            .FirstOrDefault(File.Exists);
    }

    internal static void Open(bool french)
    {
        try
        {
            var chrome=FindChrome()??throw new InvalidDataException("Google Chrome executable unavailable.");
            using var browser=Process.Start(Plan(chrome,AppContext.BaseDirectory,french));
            Console.WriteLine(french?"CAST : vérifie la fenêtre Planetary dans Chrome, puis caste cet onglet. Aucun flux démarré.":"CAST: choose and verify the Planetary window in Chrome, then cast that tab. No stream started.");
        }
        catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Console.WriteLine($"CAST: {ex.Message} No stream started. Open {Path.Combine(AppContext.BaseDirectory,DirectoryName,PageName)} in Chrome manually.");
        }
    }

    internal static Vertex[] BuildBadge(int width,int height)
    {
        if(!LocationPopover.Fits(width,height)||RealText.Active is not {} font)return [];
        var r=Badge(width);
        Vector3 panel=new(.035f,.030f,.028f),ink=new(.96f,.88f,.74f),accent=new(.98f,.72f,.32f);
        var mesh=new List<Vertex>();
        var text=font.IsFrench?"DIFFUSER TV / F10":"CAST TO TV / F10";
        font.AddWheelWord(mesh,text,new(r.X+r.Width*.5f+9,r.Y+18),ink,panel,13);
        // TV pictogram, simple vector outline, not a font or fake status LED.
        Box(r.X+10,r.Y+8,18,2,accent);Box(r.X+10,r.Y+21,18,2,accent);
        Box(r.X+10,r.Y+10,2,11,accent);Box(r.X+26,r.Y+10,2,11,accent);
        Box(r.X+16,r.Y+24,6,2,accent);
        Box(r.X,r.Y,2,r.Height,accent);Box(r.X,r.Y,r.Width,r.Height,panel);
        return [..mesh];
        void Box(int x,int y,int w,int h,Vector3 c)
            =>Geometry.AddQuad(mesh,V(x,y,c),V(x+w,y,c),V(x+w,y+h,c),V(x,y+h,c));
        static Vertex V(int x,int y,Vector3 c)=>new(new(x,y,0),Vector3.Zero,c);
    }
}
