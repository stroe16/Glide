# Glide

**[Download Glide 1.2 for Windows 11 x64 (.exe)](https://github.com/stroe16/Glide/raw/refs/heads/main/dist/Glide.exe)**

Save `Glide.exe` to a folder you want to keep and double-click it. No installation is required.

SHA-256 `2E31E97237684F4718B3E46BAE589BF50BB07384C614A075D7157DCCB8D0D7E9`

Glide is a portable Windows 11 x64 desktop app. Opening **Glide.exe** scans the PC without applying changes. Choose **Platinum → Apply Platinum** for the six extra categories plus your selected Tune-up settings. Use **Optimize PC** on the standard Tune-up screen for just the original plan.

## Platinum

Expand a row to see the individual settings. Use its switch to include or exclude the whole group. Platinum selections last for this session. Glide skips settings already configured, missing or unverifiable. Windows can ask for administrator approval for each machine-wide service or network change, including undo. Canceling a prompt skips that change. Other selected changes can still go ahead.

| Category | What Glide does |
| --- | --- |
| Junk file cleanup | Moves eligible old .tmp files to the Recycle Bin. The standard plan also lets you disable supported launcher startup entries. Glide never uninstalls software. |
| Registry settings | Turns off transparency effects for this account when explicitly enabled. Some windows may update at the next sign-in. Glide does not sweep the registry for unused keys. |
| Windows services | Changes Downloaded Maps Manager from automatic to manual startup only while stopped and without dependent services. Apps can still start it. The change affects all users and may delay offline maps availability. It does not stop any service. |
| Network tuning | Checks global TCP receive window auto-tuning and receive-side scaling. Offers Normal for uniformly restricted or disabled TCP configurations and enables RSS if disabled. Skips mixed TCP profiles and policy-controlled TCP values. Leaves DNS, firewall and adapter settings alone. |
| Game smoothness | Enables Game Mode and compatible DX10/11 windowed game optimizations when explicitly off. The graphics change preserves other preferences such as Auto HDR. Relaunch the game to test. These changes cannot guarantee a stable frame rate. |
| Mouse & keyboard | Turns off pointer acceleration and trails, shortens the held-key repeat delay and increases the repeat rate where applicable. These affect pointer feel and key repeats, without changing device polling or first-press latency. Keyboard adjustments are skipped while Filter Keys is on. |

Platinum is manual. Auto care never applies its registry, gaming, service, network or input settings. Auto care has its own optional file cleanup switch.

## Your plan

Open **Tune-up** to choose what happens when you click Optimize PC. The recommended switches are saved for future runs.

- **Visual effects** turns off Windows animations for minimizing and restoring windows, menus, drop-downs, list scrolling and tooltips. Each setting is checked and saved independently.
- **Submenu delay** shortens the Windows hover delay from 400 to 150 milliseconds. Glide preserves other values.
- **Power mode** requests Best performance when plugged in on supported systems with the Balanced power plan. Battery settings stay as they are. Best performance can increase power consumption and temperature. Glide skips unsupported configurations and settings already at the target.

The first two changes target how responsive Windows feels. They do not increase CPU or GPU capacity. Some apps draw their own menus and ignore Windows effects.

## Optional actions

- **Startup apps** lets you stop supported apps from opening at sign-in. Glide looks only at recognized user startup entries for Steam, Epic Games, Battle.net, Riot Client, EA, Roblox and Medal. It skips disabled and unrecognized entries. It saves the original startup command and removes that entry. It does not close or uninstall the app. A launcher might recreate its startup entry later.
- **Old temporary files** moves eligible files to the Recycle Bin. Glide considers only top-level .tmp files in the standard local Temp folder with creation, modification and last access timestamps at least 14 days old. It skips linked, hidden, protected, active and unsafe files. A pass handles at most 100 files or 256 MiB. Files in the Recycle Bin still take up space. Use the Recycle Bin to restore them. Glide never empties it.

## Monitor

Click **CPU** or **Memory** to sort running apps by usage. Click the same heading again to reverse the order. The first CPU reading takes two samples. Apps in your session are grouped by process name. CPU uses a share of the entire processor. Memory totals can count shared pages more than once.

Search for an app or select **Can close**. Save your work, click **Close** and review the number of windows before confirming. Glide requests a normal close from the eligible windows in that group. It rechecks their identity before sending the request. Windows that cannot be verified, protected processes and apps without suitable windows are skipped. The app can ask you to save, stay open or continue in the background. Glide never force-quits it. The list pauses while you target a Close button.

## Internet

The **Internet** screen shows the adapter's local link speed and current traffic every two seconds. If Ethernet reports 100 Mbps and your plan is faster, check the cable and router port. The traffic readings include local network activity and cannot establish the speed of your plan.

1. Select **Test connection** to record a baseline. Only this test sends ten pings to Cloudflare at `1.1.1.1`. It measures median latency, jitter between successive replies and the percentage of missed replies. Some networks limit pings. A run with no replies leaves your saved results intact.
2. Review **Connection settings** and click **Optimize internet**. In addition to the TCP and RSS checks described above, you can reduce the Windows Delivery Optimization background download limit from 45% to 20%. This leaves more bandwidth for other apps during supported downloads. Updates can take longer. Glide skips existing custom or managed limits and schedules. The limit only appears here and requires administrator approval. **History → Undo settings** can restore it.
3. Use **Retest connection** under similar conditions. Lower results are better. This measures the route to one destination, so results can differ from a game's servers.

## Benchmark

Select **Benchmark → Run baseline** before changing settings. Apply your chosen changes, then select **Retest PC** with the same apps open and the same power source. Each local run takes about seven seconds. Canceling leaves previous results intact. **Use latest as baseline** starts a fresh comparison.

Glide shows the median of seven timed rounds of single-threaded integer sorting and memory copying. It compares the rates as percentages and lists settings applied or restored in Glide between runs. Higher rates indicate more work per second. Each spread is the range of the middle five rates divided by the median. Changes within 3% or the sum of both spreads are flagged as inconclusive. CPU load, temperature and background apps can affect results. A difference does not prove a specific setting caused it. Game frame rate, input delay and UI animations are outside these tests.

## Undo and automation

**History → Undo settings** restores the original values saved for a run. Undo newer changes to the same settings first. If another program changed a value, Glide skips it instead of overwriting it. Recycled files are restored separately through the Recycle Bin.

**Auto care** is off by default. Turning it on registers this copy of Glide in your account's Windows startup list. At the next sign-in, and at the first sign-in at least seven days after each check, Glide reapplies your selected recommended settings as needed and exits. File recycling has a separate switch. Auto care never changes launchers. Undo turns Auto care off so it won't reapply the changes.

Glide keeps preferences and backups in `%LOCALAPPDATA%\GlidePC\preferences.dat`, protected with Windows Data Protection for this account. Keep that file for undo. To move or remove the app, switch off Auto care first. Undo any changes you want to reverse before removing the executable. Settings persist after the app closes.

## Development

Close Glide before rebuilding. In Windows PowerShell, run `.\build.ps1 -Test` from this folder. Add `-Stage` to build a separate copy in the build folder. The build uses the Windows .NET Framework 4.8 compiler and WPF. Tests check Windows settings reads, simulated apply and restore, cleanup with project fixtures, app sampling, sorting, simulated window close requests, simulated network probes, benchmark calculations and screen rendering. Run `.\build\EngineTests.exe --store` in a normal Windows user profile to test encrypted backups with dummy data. Run `.\build\BenchmarkTests.exe --workload` for the real local workloads without saving results.

## Windows references

- [Microsoft performance tips](https://support.microsoft.com/en-us/windows/experience/performance-optimization/tips-to-improve-pc-performance-in-windows)
- [Windows visual effects and menu timing](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-systemparametersinfow)
- [Plugged-in power mode](https://learn.microsoft.com/en-us/windows/win32/api/powrprof/nf-powrprof-powersetuserconfiguredacpowermode)
- [Per-user startup entries](https://learn.microsoft.com/en-us/windows/win32/setupapi/run-and-runonce-registry-keys)
- [Windows Shell file operation flags](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-ifileoperation-setoperationflags)
- [Windows 11 gaming settings](https://learn.microsoft.com/en-us/windows/apps/develop/settings/settings-windows-11)
- [Optimizations for windowed games](https://support.microsoft.com/en-us/windows/hardware/display-graphics/optimizations-for-windowed-games-in-windows-11)
- [Windows service configuration](https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/sc-config)
- [TCP network configuration](https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/netsh-interface)
- [Delivery Optimization bandwidth settings](https://learn.microsoft.com/en-us/windows/deployment/do/waas-delivery-optimization-reference)
