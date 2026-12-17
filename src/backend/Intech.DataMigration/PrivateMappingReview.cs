using System.Diagnostics;
using System.Text.Json;

namespace Intech.DataMigration;

public static class PrivateMappingReview
{
    public static void Open(ProtectedWorkspace vault,string id)
    {
        if(!OperatingSystem.IsWindows())throw new MigrationFault("private_review_requires_windows_desktop");
        var packet=vault.ReadJson<PrivateMappingPacket>(id,"mapping-packet.protected");
        // Source values stay in process memory and a local plain-text WPF control, never stdout or HTML/network.
        const string script="Add-Type -AssemblyName PresentationFramework; $text=[Console]::In.ReadToEnd(); $window=New-Object Windows.Window; $window.Title='INTECH - Private mapping review (view only)'; $window.Width=1100; $window.Height=800; $box=New-Object Windows.Controls.TextBox; $box.IsReadOnly=$true; $box.AcceptsReturn=$true; $box.TextWrapping='NoWrap'; $box.VerticalScrollBarVisibility='Auto'; $box.HorizontalScrollBarVisibility='Auto'; $box.FontFamily='Consolas'; $box.FontSize=13; $box.Text=$text; $window.Content=$box; [void]$window.ShowDialog(); $box.Clear(); $text=$null;";
        var info=new ProcessStartInfo("powershell.exe"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(var arg in new[]{"-NoProfile","-STA","-WindowStyle","Hidden","-Command",script})info.ArgumentList.Add(arg);
        var process=Process.Start(info)??throw new MigrationFault("private_review_unavailable");
        process.StandardInput.Write(JsonSerializer.Serialize(packet,new JsonSerializerOptions{WriteIndented=true}));process.StandardInput.Close();
        _=process.StandardOutput.BaseStream.CopyToAsync(Stream.Null);_=process.StandardError.BaseStream.CopyToAsync(Stream.Null);
        Console.WriteLine("Private local review window opened. View only; no approval was created and no source values printed.");
    }
}
