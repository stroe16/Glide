using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Glide
{
    // One registry value per setting. Neither the file on disk nor the caller
    // supplies a registry path. Missing values retain their Windows default.
    internal static class DesktopOptions
    {
        const string Transparency = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        const string GameBar = @"Software\Microsoft\GameBar";
        const string Graphics = @"Software\Microsoft\DirectX\UserGpuPreferences";
        const string GraphicsName = "DirectXUserGlobalSettings";
        const string FlipFlag = "SwapEffectUpgradeEnable=";

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr param, string area,
                                                uint flags, uint timeout, out IntPtr result);

        static object ReadRaw(RegistryKey key, string name, RegistryValueKind kind)
        {
            if (key == null) return null;
            object raw = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (raw != null && key.GetValueKind(name) != kind)
                throw new InvalidOperationException("Unexpected registry type. Keeping the current value.");
            return raw;
        }

        internal static string Binary(object raw)
        {
            if (raw == null) return null;
            if (raw is int && (int)raw == 0) return "off";
            if (raw is int && (int)raw == 1) return "on";
            throw new InvalidOperationException("Keeping a nonstandard registry value.");
        }

        static int Value(string state)
        {
            if (state == "on") return 1;
            if (state == "off") return 0;
            throw new InvalidOperationException("Invalid switch value.");
        }

        static Setting Toggle(string id, string label, string goal, string path, string name)
        {
            return new Setting {
                Key=id, Label=label, Goal=goal,
                Read=()=>{
                    using (var key=Registry.CurrentUser.OpenSubKey(path))
                        return Binary(ReadRaw(key,name,RegistryValueKind.DWord));
                },
                Write=(expected,value)=>{
                    using (var key=Registry.CurrentUser.OpenSubKey(path,true))
                    {
                        if (key==null || expected==null || Binary(ReadRaw(key,name,RegistryValueKind.DWord))!=expected)
                            throw SystemOptions.Conflict();
                        key.SetValue(name,Value(value),RegistryValueKind.DWord);
                    }
                    if (path==Transparency)
                    {
                        IntPtr ignored;
                        SendMessageTimeout(new IntPtr(0xffff),0x1a,IntPtr.Zero,"ImmersiveColorSet",0x0002,100,out ignored);
                    }
                }
            };
        }

        // Other preferences such as Auto HDR share this string. Only replace
        // an existing, unambiguous flag. Do not construct a new global setting.
        internal static string FlipState(string raw)
        {
            if (String.IsNullOrEmpty(raw)) return null;
            string[] parts = raw.Split(';').Where(t => t.TrimStart().StartsWith(FlipFlag,StringComparison.OrdinalIgnoreCase)).ToArray();
            if (parts.Length==0) return null;
            if (parts.Length==1 && parts[0]==FlipFlag+"0") return "off";
            if (parts.Length==1 && parts[0]==FlipFlag+"1") return "on";
            throw new InvalidOperationException("Keeping a custom graphics configuration.");
        }

        internal static string UpdateFlip(string raw,string expected,string next)
        {
            if (expected==null || FlipState(raw)!=expected) throw SystemOptions.Conflict();
            string[] parts=raw.Split(';');
            int i=Array.IndexOf(parts,FlipFlag+Value(expected));
            parts[i]=FlipFlag+Value(next);
            return String.Join(";",parts);
        }

        static Setting WindowedGames()
        {
            return new Setting {
                Key="gaming.flip", Label="Windowed game optimizations", Goal="on",
                Read=()=>{
                    object build = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion","CurrentBuild",null);
                    int number;
                    if (!Int32.TryParse(build as string,out number) || number<22621)
                        throw new InvalidOperationException("Requires Windows 11 version 22H2 or later.");
                    using (var key=Registry.CurrentUser.OpenSubKey(Graphics))
                        return FlipState((string)ReadRaw(key,GraphicsName,RegistryValueKind.String));
                },
                Write=(expected,value)=>{
                    using (var key=Registry.CurrentUser.OpenSubKey(Graphics,true))
                    {
                        string raw=(string)ReadRaw(key,GraphicsName,RegistryValueKind.String);
                        string updated=UpdateFlip(raw,expected,value);
                        if (key==null || (string)ReadRaw(key,GraphicsName,RegistryValueKind.String)!=raw)
                            throw SystemOptions.Conflict();
                        key.SetValue(GraphicsName,updated,RegistryValueKind.String);
                    }
                }
            };
        }

        public static IEnumerable<Setting> All()
        {
            yield return Toggle("registry.transparency","Transparency effects","off",Transparency,"EnableTransparency");
            yield return Toggle("gaming.mode","Windows Game Mode","on",GameBar,"AutoGameModeEnabled");
            yield return WindowedGames();
        }

        public static string Describe(string key,string label,string before,string after)
        {
            return label+"   ·   "+(before=="on" ? "On" : "Off")+" → "+(after=="on" ? "On" : "Off");
        }

        public static string Detail(Setting s)
        {
            if (s.Before==null) return "Windows default. No explicit setting to change.";
            if (s.Key=="registry.transparency")
                return s.Ready ? "Turn off translucent surfaces for this account. Some apps update at sign-in." : "Transparency is already off.";
            if (s.Key=="gaming.mode")
                return s.Ready ? "Enable Game Mode to prioritize games. Frame stability depends on the game and hardware." : "Game Mode is already on.";
            return s.Ready ? "Use the newer presentation mode for compatible windowed DX10/11 games. Relaunch the game afterward." :
                "Windowed game optimizations are already on.";
        }
    }
}
