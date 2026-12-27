# FocusOS 0.5.9

Create a local Windows workspace mode, add applications and HTTPS websites, then start them together. The UI uses React and TypeScript in a WebView2 window. The C# backend starts with the desktop app, binds to an ephemeral loopback port and stores modes in Windows SQLite.

## Install on Windows x64

Quit any running copy from the system tray, then run FocusOS-0.5.9-Setup.exe for a per-user installation. Setup adds a Start menu entry, offers a desktop shortcut and leaves automatic startup optional. The installer includes the built React UI. It requires WebView2 and the .NET 10 Desktop and ASP.NET Core runtimes. The existing .NET SDK used for the source version includes those runtimes.

Use Desktop widget to show the translucent top-right control. The widget sits in the upper-right corner of the primary desktop, behind other windows. Enable **Drag widget** to move it by its logo. Turn dragging off to lock the saved position or use **Reset position** to return to the corner. Click the round logo to expand **Modes** or **Checklist**. Type a task and press Enter or click the plus button to add it. Closing the dashboard keeps FocusOS in the system tray even with the widget disabled. Click the tray icon to reopen the dashboard or right-click and choose Quit FocusOS to exit. With Start with Windows enabled, the app starts at sign-in and shows only the widget if enabled. Tasks and widget visibility share the existing local SQLite database. Use the dashboard to edit, reorder or remove tasks.

Application checks Windows AppsFolder packages (including ChatGPT), Start menu shortcuts and registered app paths against the curated list in backend/AppIcons.cs. The picker shows nine top matches with icons. Hover for names. Packaged launches resolve the installed app ID again before opening it. Search includes all recognized apps with icons. The widget uses transparent layers, rounded controls and soft edges. Motion follows the Windows animation preference. Use Browse for portable programs and apps Windows does not list. Only choose apps and shortcuts you trust. To uninstall, quit FocusOS and remove it from Windows Installed apps. Local data stays in place.

## First run from source

On Windows x64, install the .NET 10 SDK, WebView2 Runtime and Node.js 22.12+ with npm. Start.cmd can also use Visual Studio 2026 Community's bundled npm. Open Start.cmd to install missing frontend dependencies, build React and run the desktop app. The first install needs the npm registry. WebView2 SDK references use the installed Visual Studio copy if present, otherwise the project restores Microsoft.Web.WebView2 from NuGet.

Pick a template or choose New mode. Select trusted local executables and add HTTPS addresses. Save, review the mode and click Launch. Applications run as the current Windows user. Websites open in the default browser. FocusOS looks for existing windows before launching another copy. It can restore minimized apps, including Start menu and packaged apps. Windows controls which window receives focus. Steam and Discord use their own activation commands. FocusOS checks whether the Discord window responds to Windows messages and leaves hidden windows to Discord. Launch requested means Windows accepted the request. It does not confirm that the application finished starting.

## Debugging

Open FocusOS.code-workspace in VS Code or run OpenCode.cmd. Use Run and Debug (F5) and choose a profile.

- **API only (simulated launches)** starts the server without React or npm. It prints a temporary URL and key in the integrated terminal. Keep the key private.
- **Desktop preview (simulated launches)** builds the UI and runs it with a separate database. The Launch button returns preview results without opening targets.
- **Desktop (real launches)** starts selected applications and websites. In Debug you can inspect the web interface with F12.

Useful breakpoints include Save and the activation loop in backend/Api.cs, WindowsLauncher.Run in backend/Modes.cs, and ModeStore.Save in backend/ModeStore.cs. The editor and HTTP client are in frontend/App.tsx. The file picker is in desktop/Program.cs.

Run the backend checks with `dotnet run --project tests`. The checks use temporary storage and do not start a user's apps.

### Test an API request in PowerShell

Start the API only profile first. Use the current URL and key printed by that process.

```powershell
$server = Read-Host "Server URL without trailing slash"
$headers = @{ 'X-Focus-Key' = Read-Host "Temporary key" }
$draft = @{ name='Study'; accent='lime'; actions=@(@{kind='web';target='https://www.mtsu.edu/'}) }
$mode = Invoke-RestMethod -Method Post -Uri "$server/api/modes" -Headers $headers -ContentType 'application/json' -Body ($draft | ConvertTo-Json -Depth 4)
Invoke-RestMethod -Method Post -Uri "$server/api/modes/$($mode.id)/activate" -Headers $headers
```

GET and POST /api/modes list and create modes. PUT and DELETE /api/modes/{id} edit or remove a mode. POST /api/modes/{id}/activate requests activation. Each mode accepts 1–15 actions.

## Storage and scope

Modes are stored in %LOCALAPPDATA%\FocusOS under Data, Preview or Debug. Paths and URLs are local data and are not encrypted. Avoid saving sensitive URLs. Quit stops the API. There is no cloud account or session tracking.
