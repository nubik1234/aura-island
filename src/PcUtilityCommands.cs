using System;
using System.IO;

namespace Aura;

internal sealed partial class Island
{
    private bool TryPcUtilityCommand(string command)
    {
        var target = command switch
        {
            "открой параметры звука" or "открой настройки звука" => "ms-settings:sound",
            "открой микшер громкости" => "ms-settings:apps-volume",
            "открой настройки сети" or "открой настройки интернета" => "ms-settings:network-status",
            "открой настройки экрана" or "открой параметры экрана" => "ms-settings:display",
            "открой настройки блютуз" or "открой настройки bluetooth" => "ms-settings:bluetooth",
            "открой установленные приложения" => "ms-settings:appsfeatures",
            "открой настройки питания" => "ms-settings:powersleep",
            "открой параметры windows" or "открой настройки windows" => "ms-settings:",
            "открой диспетчер задач" or "покажи диспетчер задач" or "запусти диспетчер задач" =>
                Path.Combine(Environment.SystemDirectory, "Taskmgr.exe"),
            _ => null
        };
        if (target is null) return false;
        try
        {
            if (!verify) Desktop.Open(target);
            Announce("Открываю окно Windows");
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
        { Announce("Не удалось открыть окно Windows"); }
        return true;
    }
}
