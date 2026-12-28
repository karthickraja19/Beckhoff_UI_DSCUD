# SOP: Building the application UI - complete developer manual

**Application:** Odyssey Master (Beckhoff), solution `Odyssey.Master.Beckhoff.sln`

**For:** a new developer who knows basic C# and has never seen this application or TwinCAT

**Written from:** the source code of commit `3db0ad3` (branch `main`) and the uncommitted changes of 2026-12-29 in the project folder (the 9-Point and Static & Dynamic tabs as event-based pages)

## Revision history

| Version | Date | Change |
|---|---|---|
| 1.0 | 2026-12-29 | First issue, written from the source code |
| 1.1 | 2026-12-29 | Section 39 added: event-based pages (Windows Forms style) with TwinCAT. The 9-Point and Static & Dynamic tabs described as they are now |

## How to use this manual

- New here? Read sections 1 to 8 in order. Then do the exercises of section 33 one after the other. They build one working page, step by step.
- You know Windows Forms and want a page with `Click` methods? Read sections 4, 18 and 39.
- Looking for a file, a button or a PLC variable? Use Ctrl+F in sections 34, 35 and 36.
- Something is broken? Go to section 30.
- The file is large. Open it in Visual Studio Code (preview: Ctrl+Shift+V); a web viewer may cut it off or refuse it. The `mermaid` blocks are diagrams: use a viewer that supports Mermaid. Their text can be read without it.

Words used in the text:

| Mark | Meaning |
|---|---|
| **Existing** | The code is in the project today |
| **New** | You type it, normally in an exercise |
| **Recommended** | Advice of this manual. The project does not do it today |
| **General guidance** | A TwinCAT or WPF rule that is not specific to this project |

In a code block with `+` at the start of a line, the `+` lines are new, the `-` lines are removed, and the other lines are already there so that you can find the place. **Do not type the `+`.** A line with `...` means that other code lies between.

> **Safety.** Many buttons of this application move a real machine. Never test a command that can move something on live equipment without an approved commissioning and safety procedure. Use a TwinCAT runtime on your own PC, a simulator or a controlled test bench. The emergency stop and the safety PLC protect people; this application does not.

> **Secrets.** Never put real passwords, badge numbers, tokens or customer addresses into code, documents, screenshots or test data. `Data\AccessDatabase.json` (badges) and `Data\Users.csv` (accounts of the older V3 software) are such files.

## Table of contents

- [1. Introduction and Scope](#1-introduction-and-scope)
- [2. Application Overview](#2-application-overview)
- [3. Software and Hardware Requirements](#3-software-and-hardware-requirements)
- [4. Development Environment Setup](#4-development-environment-setup)
- [5. Complete Project Folder Structure](#5-complete-project-folder-structure)
- [6. Application Architecture](#6-application-architecture)
- [7. Startup and Execution Flow](#7-startup-and-execution-flow)
- [8. Main Window and Navigation](#8-main-window-and-navigation)
- [9. Complete Screen Inventory](#9-complete-screen-inventory)
- [10. Screen-by-Screen Implementation](#10-screen-by-screen-implementation)
- [11. Main Tab Implementation](#11-main-tab-implementation)
- [12. Child Tab and Page Implementation](#12-child-tab-and-page-implementation)
- [13. UI Controls and Button Implementation](#13-ui-controls-and-button-implementation)
- [14. Event Handler Implementation](#14-event-handler-implementation)
- [15. Backend Architecture](#15-backend-architecture)
- [16. Backend-to-UI Communication](#16-backend-to-ui-communication)
- [17. TwinCAT Communication Architecture](#17-twincat-communication-architecture)
- [18. TwinCAT Connection Configuration](#18-twincat-connection-configuration)
- [19. PLC Variable Mapping](#19-plc-variable-mapping)
- [20. TwinCAT Read Operations](#20-twincat-read-operations)
- [21. TwinCAT Write Operations](#21-twincat-write-operations)
- [22. Subscription Architecture](#22-subscription-architecture)
- [23. Subscription Creation and Management](#23-subscription-creation-and-management)
- [24. PLC-to-UI](#24-plc-to-ui)
- [25. UI-to-PLC](#25-ui-to-plc)
- [26. Bidirectional Communication](#26-bidirectional-communication)
- [27. Reusable Components and Patterns](#27-reusable-components-and-patterns)
- [28. Application Configuration](#28-application-configuration)
- [29. Logging and Exception Handling](#29-logging-and-exception-handling)
- [30. Error Handling and Troubleshooting](#30-error-handling-and-troubleshooting)
- [31. Build and Deployment](#31-build-and-deployment)
- [32. Testing and Validation](#32-testing-and-validation)
- [33. Practical Exercises](#33-practical-exercises)
- [34. Complete File and Class Reference](#34-complete-file-and-class-reference)
- [35. TwinCAT Variable Mapping Master Sheet](#35-twincat-variable-mapping-master-sheet)
- [36. UI Control Mapping Master Sheet](#36-ui-control-mapping-master-sheet)
- [37. Glossary](#37-glossary)
- [38. Appendix and Code References](#38-appendix-and-code-references)
- [39. Event-Based Pages (WinForms Style) with TwinCAT](#39-event-based-pages-winforms-style-with-twincat)

---

## 1. Introduction and Scope

### 1.1 What this manual covers

How the screens of this application are built, how they talk to the PLC, and how you change or extend them safely. All projects of the solution were inspected; section 38.1 is the tracking list.

It does not teach PLC programming. The PLC program is a different project. Where a new PLC variable is needed, the manual says so.

Related documents in the same `Docs` folder:

| Document | Content |
|---|---|
| [TwinCAT_Integration.md](TwinCAT_Integration.md) | What the HMI expects from the PLC, and what the PLC still has to provide |
| [SOP_HIVE.md](SOP_HIVE.md), [SOP_Glue.md](SOP_Glue.md), [SOP_Health.md](SOP_Health.md), [SOP_Axes.md](SOP_Axes.md) | Every method of HIVE reporting and of three tabs of the Data page |
| `AGENTS.md` (solution folder) | The architecture decisions and why they were taken. Read it before a larger change |

### 1.2 Five ideas to remember

1. **The PLC owns the machine.** Sequences, movement, interlocks and alarms are in the PLC. The application shows, asks and stores. (One exception, by decision: the 5-axis calibration in `Master.Sequences`.)
2. **A screen is a pair.** A *View* (`.xaml`) says how it looks. A *ViewModel* (`.cs`) says what it does.
3. **A ViewModel never touches TwinCAT.** It calls an interface. A class in `Nova.Wpf.App` implements the interface and talks to the PLC. (Exceptions, by decision: the calibration tabs. Two of them, 9-Point and Static & Dynamic, have no ViewModel at all; section 39.)
4. **PLC names are in one file**, `Data\PlcSymbols.json`. No name is written in C#. (Exception: the two event-based tabs of section 39.)
5. **Nothing is invented on screen.** No PLC value means a dash, "Waiting for PLC" or "not available", never a made-up number.

### 1.3 What could not be verified

| Point | Why |
|---|---|
| Behaviour on the real machine | Everything here comes from the code. The application was not run against a PLC, HIVE or MES for this manual |
| The PLC side of each variable | The PLC project was not available. Types come from the comments in `PlcSymbols.json` and from the C# structs |
| The exercise code | Every stage was compiled. The page of section 39 was compiled and run with simulated values. The finished code was also run with a simulated service (page, tabs, buttons, follow and release, connection loss). It was not run against a PLC |

---

## 2. Application Overview

### 2.1 What it is

A **WPF** desktop application (*Windows Presentation Foundation*, the Windows technology that describes screens in XAML). It is not Windows Forms, not Blazor and not a web page. It is the *HMI* (human-machine interface) of a dispensing machine that a Beckhoff PLC controls.

| Topic | In this project |
|---|---|
| UI | WPF, .NET Framework 4.7.2, C# 7.3 |
| Pattern | MVVM (Model - View - ViewModel) with `CommunityToolkit.Mvvm` 8.4.2 |
| Object creation | `Microsoft.Extensions.DependencyInjection` 10.0.9. Services are registered as singletons |
| PLC | Beckhoff TwinCAT 3 over ADS, package `Beckhoff.TwinCAT.Ads` 7.0.317, wrapped by the `Teal.Library.*` projects |
| Database | SQL Server, database `TEAL_Master`, through `System.Data.SqlClient` |
| Charts and controls | LiveCharts2 2.0.4, HandyControl 3.5.1, Lucide icons |
| Logs | NLog 6.1.0 behind `Teal.Library.Log.Logger` |
| Timed jobs | Quartz 3.19.1 in `Master.Scheduler` |
| Images and calibration maths | OpenCvSharp4 in `Master.Sequences` |

### 2.2 What a user can do

| Page | Use |
|---|---|
| Home | Machine state chart, error statistics, input/output numbers, parameters, device connections |
| Alarm | Alarm history |
| Config | Machine configuration, recipes, calibration |
| Data | Production, glue, health and axis data |
| Vision | The newest camera images |
| Setting | General settings, manual operation, CNC, access, doors, HIVE, maintenance, RMS, log |

### 2.3 How it looks

```text
+--------------------------------------------------------------------------------+
| [Home][Alarm][Config][Data][Vision][Setting]  |  SKU plate  | [>][||][#] [L3] |
|  page buttons (NavItems)                       |  station id | Start     [HIVE]|
|                                                |             | Pause Stop  logo|
+--------------------------------------------------------------------------------+
|                                                                                |
|                         current page (CurrentPage)                             |
|                                                                                |
+--------------------------------------------------------------------------------+
```

This is `AudioShellView.xaml`: a bar on top and one `ContentControl` below it.

### 2.4 Parts that are incomplete or not used

A new developer loses time on these, so know them first.

| Item | State today |
|---|---|
| 67 entries of `PlcSymbols.json` | Blank: the PLC has no variable yet. Among them homing (`Commands.HomingStart`), the finished-unit signals, all glue values, the unit record. The screen says "not available" or "not connected" |
| HMI heartbeat (`TwincatHmiHeartbeat`) | Written and started, but `Commands.Heartbeat` is not in the shipped `PlcSymbols.json`, so nothing is sent. Add the entry when the PLC has the variable (row 28 of the PLC list in `TwinCAT_Integration.md`) |
| SFC & PDCA tab | No driver. The tab lists no device |
| Laser > Reset button | The map has no `Reset` member for the laser, so the button is not available |
| `AuthShellView` / `AuthShellViewModel` | Still in the code, no longer shown |
| `ConvertBack` of four converters | Throws `NotImplementedException`. Use these converters one-way only |
| `Data\*.xml`, `Data\PlcSymbols - Copy.json`, `Data\Config.csv.bak`, `Data\Users.csv` | Left over from V3 or from editing. `PlcSymbols - Copy.json` is not read |
| Shipped `PlcSymbols.json` axis keys | `Cnc.AxisIndex` still says `A` and `R`. The code reads them as `B` and `C` |
| `BypassAccessLevels` = `true` in `App.config` | Commissioning only. It opens protected pages without a login. **Set it to `false` before the machine ships** |
| Automated tests | There is no unit test project |
| `AGENTS.md`, library bullet | Says the `Teal.Library.*` DLLs come from outside. In this copy they are projects of the solution |

---

## 3. Software and Hardware Requirements

| Needed | For | Note |
|---|---|---|
| Windows 10 or 11, 64 bit | Everything | The build of this manual ran on Windows 11 |
| Visual Studio 2022, workload ".NET desktop development" | Edit and build | Includes MSBuild and the WPF designer |
| .NET Framework 4.7.2 developer pack | Build | Choose it in the Visual Studio Installer |
| TwinCAT 3 (at least the ADS router) | Talk to a PLC | Without it the application starts and shows that the PLC is not reachable |
| TwinCAT 3 XAE | Create the exercise variables | XAE is the engineering tool. A local runtime is enough for training |
| SQL Server or LocalDB | History, shifts, health | Without a database the pages say that there is no history |
| Git | Source control | |

Hardware for the real machine: a PC with a network link to the PLC. If the 24-hour qualification run is used, a network card named `HIVE` is required as well.

---

## 4. Development Environment Setup

Follow the steps in order.

1. **Get the source.** Clone the repository to a short path, for example `D:\Odyssey`. *Why:* the deepest paths in `packages` pass Windows' 260 characters under a long folder.
2. **Open** `Odyssey.Master.Beckhoff.sln` in Visual Studio.
3. **Restore packages.** Right-click the solution > *Restore NuGet Packages*. `NuGet.config` puts them in `packages\` in the solution folder. *Expected:* no red errors in the Output window. The first restore needs internet unless `packages\` came with the copy.
4. **Choose** configuration `Debug` and platform `Any CPU` in the toolbar.
5. **Set the start project.** Right-click `Nova.Wpf.App` > *Set as Startup Project*.
6. **Use a training data folder.** Open `Nova.Wpf.App\App.config` and change one value on your PC:

   ```xml
   <add key="TealDataDirectory" value="C:\TEAL\DataTraining" />
   ```

   *Why:* the application copies its default files into this folder at the first start and reads them from there. Your own folder keeps you away from machine data. Do not commit this change.
7. **Point it to your own PLC runtime.** Start once so that the folder is filled, close the application, then open `C:\TEAL\DataTraining\CardsConfiguration.json` and set `ConnectionId` to `127.0.0.1.1.1` (the runtime on this PC). *Why:* the shipped address belongs to a machine.
8. **Switch HIVE off at your desk.** In `App.config` set `HiveEnabled` to `false`. On the production line it must be `true`.
9. **Build** with Ctrl+Shift+B. *Expected:* "Build succeeded". Warnings are normal: the baseline of this manual had 27.
10. **Run** with F5. *Expected:* the window with the indicator bar opens. Without a PLC, warnings appear and the values stay empty.

> **Always build normally.** Do not run MSBuild targets such as `Compile` alone for `Nova.Wpf.App`. That leaves the settings file beside the exe without its binding redirects, and the application then fails at start.

Database for development (optional): create `TEAL_Master` with `Master.DB.Scripts\Master_Teal_db_Schema.sql`, then run `Shift_default_data.sql`, `CustomLogTables.sql`, `ShiftOEEStatus.sql`, `GlueData.sql`, `ProductionData_AddTossing.sql` and `UserManagement.sql`. Read each script first. The code never creates or changes a table itself.

---

## 5. Complete Project Folder Structure

### 5.1 The projects

| Project | Target | Content |
|---|---|---|
| `Nova.Wpf.App` | net472, C# 7.3 | Start, dependency injection, all views, all services, the TwinCAT side |
| `Nova.Wpf.UI` | net472, C# 7.3 | Styles, colours, icons, small reusable controls, translation of texts |
| `Nova.ViewModels` | netstandard2.0, C# 8 | The ViewModels. No WPF and no TwinCAT |
| `Nova.Abstractions` | netstandard2.0 | Interfaces and data classes only |
| `Nova.Alarm` | net472 | `PlcSubscriptions` (every live PLC value) and the alarm monitor |
| `Nova.Hive` | net472 | HIVE reporting and its pop-ups |
| `Nova.RemoteQualification` | net472 | The 24-hour qualification run |
| `Master.Configuration` | net472 | Reads the device files `Data\*.json` and creates the library objects |
| `Master.Repository` | netstandard2.0 | All database access |
| `Master.Scheduler` | net472 | Timed jobs: old files, old rows, shift change |
| `Master.SharedUtilities` | net472 | Shift, OEE and health calculations |
| `Master.Sequences` | net472 | The 5-axis calibration |
| `Teal.Library.*` (8 projects) | net472 / netstandard | The Beckhoff device library: card, servo, stepper, cylinder, vacuum, TCP devices, logger |
| `Master.DB.Scripts` | SQL files | Table definitions |

### 5.2 Which project may use which

```mermaid
flowchart TD
  App[Nova.Wpf.App<br/>start, views, PLC services] --> UI[Nova.Wpf.UI]
  App --> VM[Nova.ViewModels]
  App --> Hive[Nova.Hive]
  App --> Alarm[Nova.Alarm]
  App --> Cfg[Master.Configuration]
  App --> Repo[Master.Repository]
  App --> Sched[Master.Scheduler]
  App --> Seq[Master.Sequences]
  VM --> Abs[Nova.Abstractions]
  Hive --> Alarm
  Alarm --> Abs
  Repo --> Abs
  Seq --> Abs
  Cfg --> Lib[Teal.Library.*]
  App --> Lib
  Lib --> ADS[Beckhoff.TwinCAT.Ads]
```

*Rule:* `Nova.ViewModels` may only see `Nova.Abstractions`. If you need `using TwinCAT.Ads` or `using System.Windows` in a ViewModel, the code is in the wrong project.

### 5.3 Where to put or find a thing

| I need... | Folder |
|---|---|
| A page's layout | `Nova.Wpf.App\Views\Pages\` |
| A page's logic | `Nova.ViewModels\Pages\` |
| The bar on top | `Nova.Wpf.App\Views\Shells\AudioShellView.xaml`, `Nova.ViewModels\Shells\AudioShellViewModel.cs` |
| Which view belongs to which ViewModel | `Nova.Wpf.App\DataTemplates.xaml` |
| Registration of a service | `Nova.Wpf.App\App.xaml.cs`, method `ConfigureServices` |
| An interface | `Nova.Abstractions\Services\` |
| PLC code | `Nova.Wpf.App\Services\Twincat\` |
| PLC names | `Nova.Wpf.App\Data\PlcSymbols.json` and `Services\Twincat\Mapping\PlcSymbolMap.cs` |
| Live values | `Nova.Alarm\PlcSubscriptions.cs` |
| Calibration tabs | `Nova.Wpf.App\Calibrations\` |
| Styles | `Nova.Wpf.UI\Styles\`, `Nova.Wpf.UI\Themes\` |
| Icons | `Nova.Wpf.UI\Assets\Icons\` |
| Translations | `Nova.Wpf.App\Localization\Strings.resx`, `Strings.vi.resx`, `Strings.zh-CN.resx` |
| Settings | `Nova.Wpf.App\App.config`; log settings in `NLog.config` |

**Namespaces do not follow the folders.** Files were moved into groups but kept their old namespace. For example, `Nova.ViewModels\Pages\Setting\Tabs\SettingsTabBase.cs` is in namespace `Nova.ViewModels.Pages.Audio`. Search by class name.

---

## 6. Application Architecture

### 6.1 The layers

```mermaid
flowchart LR
  subgraph Screen
    V[View .xaml]
    VM[ViewModel .cs]
  end
  subgraph Contracts
    I[Interface in Nova.Abstractions]
  end
  subgraph Backend
    S[Service in Nova.Wpf.App]
    P[TwincatPlcConnection]
    SUB[PlcSubscriptions]
  end
  PLC[(TwinCAT PLC)]
  V -- "Command binding" --> VM
  VM -- "property changed" --> V
  VM --> I
  I -.implemented by.-> S
  S -- "read, write" --> P --> PLC
  PLC -- "notification" --> SUB --> S
  S -- "Changed event" --> VM
```

### 6.2 Terms you need now

| Term | Meaning |
|---|---|
| *Binding* | A line in XAML that ties a control to a property: `Text="{Binding CountText}"` |
| *Command* | An object with `Execute` and `CanExecute`. A button calls it, and is grey while `CanExecute` is false |
| *DataContext* | The object that the bindings of a view look at, normally its ViewModel |
| *DataTemplate* | The rule "for this ViewModel type, draw this view" |
| *Singleton* | An object that exists once for the life of the application |
| *Dependency injection (DI)* | A container creates the objects and passes each one what its constructor asks for |
| *ADS* | Beckhoff's protocol between a PC program and the PLC |
| *Symbol* | The full name of a PLC variable, for example `MAIN.bStartPb` |

### 6.3 A real click, from the finger to the PLC and back

The Start button of the bar:

```mermaid
sequenceDiagram
  actor U as Operator
  participant B as Button (AudioShellView.xaml)
  participant VM as AudioShellViewModel
  participant O as TwincatMachineOrchestrator
  participant C as TwincatPlcConnection
  participant P as PLC
  participant S as PlcSubscriptions
  U->>B: click
  B->>VM: StartMachineCommand
  VM->>VM: StartMachineAsync (RMS check when enabled)
  VM->>O: IMachineOrchestrator.StartAutoAsync()
  O->>O: Pulse, on a worker thread
  O->>C: WriteSymbol("MAIN.bStartPb", true)
  C->>P: ADS write
  O->>O: wait 200 ms
  O->>C: WriteSymbol("MAIN.bStartPb", false)
  P->>P: FB_ModeSelection acts on the rising edge
  P-->>S: GVL_Module.eStationState changed
  S-->>O: ValueChanged
  O-->>VM: OnMachineStatusChanged
  VM-->>B: new icon state, buttons enabled or disabled
```

The screen does **not** assume that the machine started. It changes only when the PLC reports the new state. Keep this rule in your own code.

---

## 7. Startup and Execution Flow

### 7.1 Start

```mermaid
flowchart TD
  A[Exe starts, App.OnStartup] --> B[Culture, control fixes, crash handlers]
  B --> C[NLog.config]
  C --> D[ConfigureServices]
  D --> D1[ResolveDataDirectory: copy missing Data files]
  D1 --> D2[Database repositories, if there is a database]
  D2 --> D3[MachineConfiguration.Load: the PLC card must be usable]
  D3 --> D4[PlcSymbolMap.Load]
  D4 --> D5[Connection, subscriptions, devices, services, ViewModels]
  D5 --> E[BuildServiceProvider]
  E --> F[MainWindow.Show]
  F --> G[Start PLC subscriptions, checks, logs, monitors, HIVE]
  G --> H[Scheduler in the background]
  H --> I[Show collected startup warnings once]
  D -- exception --> X[Message: Fatal Error during Application Startup]
```

Everything is in `Nova.Wpf.App\App.xaml.cs`. The core of the start method:

File: `Nova.Wpf.App/App.xaml.cs`

```csharp
var services = new ServiceCollection();
ConfigureServices(services);
_serviceProvider = services.BuildServiceProvider();

```

- `ConfigureServices(services)` fills the list of what can be created.
- `BuildServiceProvider()` makes the container. From now on `GetRequiredService<T>()` returns the one object of type `T`.
- Nothing talks to the PLC before `MainWindow.Show()`. *Why:* the operator sees the window even when the PLC is off.

### 7.2 While it runs

| Thread | Does | Your rule |
|---|---|---|
| UI thread (*dispatcher*) | Draws, handles clicks, runs ViewModel code | Never block it. No PLC call here |
| ADS notification thread | Brings new PLC values, raises `ValueChanged` | No PLC call, no lock, no UI. Pass the news on |
| Worker threads (`Task.Run`) | PLC reads and writes, files, database | Return the result, do not touch the UI |
| Quartz threads | Jobs of `Master.Scheduler` | No UI |

### 7.3 Shutdown

`MainWindow.Window_Closing` asks a signed-in user "Do you want to logout?". Yes logs out and keeps the window open; close it again to leave. Without a login it closes directly.

`App.OnExit` then calls `RunShutdown`, which runs once only. The order matters:

1. Stop the heartbeat, monitors, IO reading and log readers.
2. Stop the alarm pop-up, HIVE and the alarm list.
3. Stop the scheduler.
4. Stop what this HMI may have left moving or enabled: steppers and the 5-axis calibration.
5. Release manual mode (`ReleaseManualModeOnExit`).
6. Stop `PlcSubscriptions`, then dispose `TwincatPlcConnection`.
7. Dispose the container. It disposes every singleton **that it created itself** and that implements `IDisposable`.

The same method runs after a crash, so the PLC does not stay in manual mode.

---

## 8. Main Window and Navigation

### 8.1 The parts

| Part | File | Job |
|---|---|---|
| `MainWindow` | `Nova.Wpf.App\MainWindow.xaml` | The Windows window. Shows the shell |
| `MainWindowViewModel` | `Nova.ViewModels` | Holds the shell |
| `AudioShellViewModel` | `Nova.ViewModels\Shells\AudioShellViewModel.cs` | The bar: `NavItems`, Start / Pause / Stop, login, HIVE chip, `CurrentPage` |
| `WpfNavigationService` | `Nova.Wpf.App\Services\Ui\WpfNavigationService.cs` | Changes the page |
| Page factory | `App.xaml.cs` | Turns a page name into a ViewModel |
| `DataTemplates.xaml` | `Nova.Wpf.App` | Turns a ViewModel into a view |

### 8.2 How a page change works

File: `Nova.Wpf.App/Services/Ui/WpfNavigationService.cs`

```csharp
public void NavigateTo(AppPageNames pageName)
{
    if (_currentPage != null && _currentPage.PageName == pageName)
    {
        return;
    }

    if (_currentPage != null)
    {
        _currentPage.OnNavigatedFrom();
    }

    PageViewModel nextPage = _pageFactory(pageName);
    _currentPage = nextPage;
    _currentPage.OnNavigatedTo();

    if (Navigated != null)
    {
        Navigated(nextPage);
    }
}
```

1. The same page again does nothing.
2. The old page gets `OnNavigatedFrom()`: stop timers, release PLC values.
3. The factory returns the page's ViewModel. A page is created at its first use and then kept, so its texts and selections survive a page change.
4. The new page gets `OnNavigatedTo()`: load, follow PLC values.
5. `Navigated` tells the shell, which sets `CurrentPage`. The `ContentControl` looks up the DataTemplate and draws the view.

The factory (existing):

File: `Nova.Wpf.App/App.xaml.cs`

```csharp
switch (pageName)
{
    case AppPageNames.Home:
        return sp.GetRequiredService<AudioHomeViewModel>();
    case AppPageNames.Alarm:
        return sp.GetRequiredService<AudioAlarmViewModel>();
    case AppPageNames.Config:
        return sp.GetRequiredService<AudioConfigViewModel>();
    case AppPageNames.Data:
        return sp.GetRequiredService<AudioDataViewModel>();
    case AppPageNames.Vision:
        return sp.GetRequiredService<AudioVisionViewModel>();
    case AppPageNames.Settings:
        return sp.GetRequiredService<AudioSettingsViewModel>();

    default:
        throw new ArgumentOutOfRangeException(nameof(pageName), pageName,
            "Not a navigable page. Manual, MachineConfig, Recipe and Calibration are hosted "
            + "inside Setting and Config rather than routed to.");
}
});
```

### 8.3 The page buttons

File: `Nova.ViewModels/Shells/AudioShellViewModel.cs`

```csharp
bool loginGated = !AccessBypass.ConfigAndSettings;
NavItems.Add(new AudioNavItem(AppPageNames.Home, "Home", "Home", false));
NavItems.Add(new AudioNavItem(AppPageNames.Alarm, "Alarm", "Alarm", false));
NavItems.Add(new AudioNavItem(AppPageNames.Config, "Config", "Config", loginGated));
NavItems.Add(new AudioNavItem(AppPageNames.Data, "Data", "Data", false));
NavItems.Add(new AudioNavItem(AppPageNames.Vision, "Vision", "Vision", false));
NavItems.Add(new AudioNavItem(AppPageNames.Settings, "Setting", "Setting", loginGated));
```

The parameters of `AudioNavItem` are: page name, icon name (*glyph*), label, login required.

`AppPageNames` holds the six pages that the customer's specification (DFM slide 42) defines. **A seventh page in the shipped product needs the customer's agreement.** Exercise 1 adds one for training only.

### 8.4 Access levels

`AccessLevel` is `None`, `Level1`, `Level2` or `Level3`. Every page based on `AudioPageViewModel` has `IsLoggedIn`, `CanEdit` (Level 2 and up) and `CanEditCritical` (Level 3). Bind buttons to them. The setting `BypassAccessLevels` lifts the login for Config and Setting during commissioning.

---

## 9. Complete Screen Inventory

48 views: pages, tabs, hosts and windows. Level "Signed in" means any level after login. With `BypassAccessLevels` = `true` Config and Setting open without a login.

| No. | Screen | How to open it | Access level | View file | Class behind it |
|---|---|---|---|---|---|
| 1 | AudioShellView | Always, after start | Any | `Nova.Wpf.App/Views/Shells/AudioShellView.xaml` | `AudioShellViewModel` |
| 2 | AuthShellView | Not opened today: `MainWindowViewModel` shows `AudioShellViewModel`; the template is still mapped | - | `Nova.Wpf.App/Views/Shells/AuthShellView.xaml` | `AuthShellViewModel` |
| 3 | LoginView | Click the access level chip, or a page that needs a login | Any | `Nova.Wpf.App/Views/Auth/LoginView.xaml` | `LoginViewModel` |
| 4 | AudioHomeView | Indicator bar > Home | Any | `Nova.Wpf.App/Views/Pages/Audio/AudioHomeView.xaml` | `AudioHomeViewModel` |
| 5 | AudioAlarmView | Indicator bar > Alarm | Any | `Nova.Wpf.App/Views/Pages/Audio/AudioAlarmView.xaml` | `AudioAlarmViewModel` |
| 6 | AudioConfigView | Indicator bar > Config | Level 2 (Recipe and Calibration: Level 3) | `Nova.Wpf.App/Views/Pages/Audio/AudioConfigView.xaml` | `AudioConfigViewModel` |
| 7 | SettingsView | Config > Machine Configs | Level 2 | `Nova.Wpf.App/Views/Pages/Settings/SettingsView.xaml` | `SettingsViewModel` |
| 8 | SettingsGroupView | Config > Machine Configs, a tab that holds sub-tabs | Level 2 | `Nova.Wpf.App/Views/Pages/Settings/SettingsGroupView.xaml` | `SettingsGroupViewModel` |
| 9 | DeviceSettingsView | Config > Machine Configs > Device Settings | Level 2 | `Nova.Wpf.App/Views/Pages/Settings/DeviceSettingsView.xaml` | `DeviceSettingsViewModel` |
| 10 | DigitalIoView | Config > Machine Configs > I/O Diagnostics | Level 2 | `Nova.Wpf.App/Views/Pages/Settings/DigitalIoView.xaml` | `DigitalIoViewModel` |
| 11 | AxisParametersView | Config > Machine Configs > Axis Configuration Settings | Level 2 | `Nova.Wpf.App/Views/Pages/Settings/AxisParametersView.xaml` | `AxisConfigurationViewModel` |
| 12 | AxisConfigurationTableView | Config > Machine Configs > Axis Configuration Settings, first sub-tab | Level 2 | `Nova.Wpf.App/Views/Pages/Settings/AxisConfigurationTableView.xaml` | `AxisConfigurationTableViewModel` |
| 13 | ConnectionGridView | Config > Machine Configs > Axis Configuration Settings, TCP/IP and Serial sub-tabs | Level 2 | `Nova.Wpf.App/Views/Pages/Settings/ConnectionGridView.xaml` | `ConnectionGridViewModel` |
| 14 | AeLimitsView | Config > Machine Configs > SFC & PDCA Settings | Level 2 | `Nova.Wpf.App/Views/Pages/Settings/AeLimitsView.xaml` | `AeLimitsViewModel` |
| 15 | RecipeView | Config > Recipe | Level 3 | `Nova.Wpf.App/Views/Pages/Recipe/RecipeView.xaml` | `RecipeViewModel` |
| 16 | GantryRecipeView | Config > Recipe > Gantry | Level 3; refused while auto runs | `Nova.Wpf.App/Views/Pages/Recipe/GantryRecipeView.xaml` | `GantryRecipeViewModel` |
| 17 | RobotRecipeView | Config > Recipe > Robot | Level 3 | `Nova.Wpf.App/Views/Pages/Recipe/RobotRecipeView.xaml` | `RobotRecipeViewModel` |
| 18 | CalibrationView | Config > Calibration | Level 3 | `Nova.Wpf.App/Views/Pages/Calibration/CalibrationView.xaml` | `CalibrationViewModel` |
| 19 | NinePointView | Config > Calibration > 9-Point | Level 3 | `Nova.Wpf.App/Calibrations/NinePoint/NinePointView.xaml` | none (event-based, marker `NinePointTab`) |
| 20 | FiveAxisView | Config > Calibration > 5-Axis | Level 3 | `Nova.Wpf.App/Calibrations/FiveAxis/FiveAxisView.xaml` | `FiveAxisCalibrationTab` |
| 21 | CameraNeedleView | Config > Calibration > Camera Needle | Level 3 | `Nova.Wpf.App/Calibrations/CameraNeedle/CameraNeedleView.xaml` | `CameraNeedleCalibration` |
| 22 | NeedleModuleView | Config > Calibration > Needle Module | Level 3 | `Nova.Wpf.App/Calibrations/NeedleModule/NeedleModuleView.xaml` | `NeedleModuleCalibration` |
| 23 | StaticDynamicView | Config > Calibration > Static & Dynamic | Level 3 | `Nova.Wpf.App/Calibrations/StaticDynamic/StaticDynamicView.xaml` | none (event-based, marker `StaticDynamicTab`) |
| 24 | CalibrationDeviceView | Config > Calibration > Camera, Robot | Level 3 | `Nova.Wpf.App/Views/Pages/Calibration/CalibrationDeviceView.xaml` | `CalibrationDeviceViewModel` |
| 25 | AudioDataView | Indicator bar > Data | Any (editing: Level 2 and 3) | `Nova.Wpf.App/Views/Pages/Audio/AudioDataView.xaml` | `AudioDataViewModel` |
| 26 | AudioVisionView | Indicator bar > Vision | Any | `Nova.Wpf.App/Views/Pages/Audio/AudioVisionView.xaml` | `AudioVisionViewModel` |
| 27 | AudioSettingsView | Indicator bar > Setting | Signed in (some tabs need Level 2 or 3) | `Nova.Wpf.App/Views/Pages/Audio/AudioSettingsView.xaml` | `AudioSettingsViewModel` |
| 28 | ManualView | Setting > Manual | Signed in | `Nova.Wpf.App/Views/Pages/Manual/ManualView.xaml` | `ManualViewModel` |
| 29 | AxisControlView | Setting > Manual > Axis | Signed in | `Nova.Wpf.App/Views/Pages/Manual/AxisControlView.xaml` | `AxisControlViewModel` |
| 30 | StepperControlView | Setting > Manual > IO Stepper | Signed in | `Nova.Wpf.App/Views/Pages/Manual/StepperControlView.xaml` | `StepperControlViewModel` |
| 31 | CylinderControlView | Setting > Manual > Cylinder | Signed in | `Nova.Wpf.App/Views/Pages/Manual/CylinderControlView.xaml` | `CylinderControlViewModel` |
| 32 | VacuumControlView | Setting > Manual > Vacuum | Signed in | `Nova.Wpf.App/Views/Pages/Manual/VacuumControlView.xaml` | `VacuumControlViewModel` |
| 33 | ConsoleDeviceView | Setting > Manual > Scanner, and SFC & PDCA | Signed in | `Nova.Wpf.App/Views/Pages/Manual/ConsoleDeviceView.xaml` | `ConsoleDeviceViewModel` |
| 34 | CameraControlView | Setting > Manual > CCD | Signed in | `Nova.Wpf.App/Views/Pages/Manual/CameraControlView.xaml` | `CameraControlViewModel` |
| 35 | RobotControlView | Setting > Manual > Robot | Signed in | `Nova.Wpf.App/Views/Pages/Manual/RobotControlView.xaml` | `RobotControlViewModel` |
| 36 | PlcDevicePanelView | Setting > Manual > Dispenser, Weighing, Vibration, Chiller, Laser | Signed in | `Nova.Wpf.App/Views/Pages/Manual/PlcDevicePanelView.xaml` | `PlcDevicePanelViewModel` |
| 37 | CncTabView | Setting > CNC | Level 3; refused while auto runs | `Nova.Wpf.App/Views/Pages/Audio/CncTabView.xaml` | `CncTabViewModel` |
| 38 | CNCRecipeView | Setting > CNC > Jog & Teach, Pre-Inspection, Post-Inspection | Level 3 | `Nova.Wpf.App/Views/Pages/Recipe/CNCRecipeView.xaml` | `CNCRecipeViewModel` |
| 39 | LogTabView | Setting > Log | Signed in | `Nova.Wpf.App/Views/Pages/Audio/LogTabView.xaml` | `LogTabViewModel` |
| 40 | AppDialogView | Opened by `IDialogService` | Any | `Nova.Wpf.App/Views/Dialogs/AppDialogView.xaml` | `AppDialogView` |
| 41 | GlueAlertWindow | Opened by `GlueWarningMonitor` | Any | `Nova.Wpf.App/Views/Dialogs/GlueAlertWindow.xaml` | `GlueAlertWindow` |
| 42 | AlarmPopup | Opened by `AlarmPopupHost` | Any; closing needs a badge | `Nova.Hive/Dialogs/AlarmPopup.xaml` | `AlarmPopup` |
| 43 | HiveStateDialog | Click the HIVE chip | Signed in | `Nova.Hive/Dialogs/HiveStateDialog.xaml` | `HiveStateDialog` |
| 44 | PlannedDowntimeDialog | HiveStateDialog > Planned downtime | Signed in | `Nova.Hive/Dialogs/PlannedDowntimeDialog.xaml` | `PlannedDowntimeDialog` |
| 45 | ManualDowntimeDialog | HiveStateDialog > Manual downtime | Signed in | `Nova.Hive/Dialogs/ManualDowntimeDialog.xaml` | `ManualDowntimeDialog` |
| 46 | OperatorDialog | Opened when HIVE needs a badge | Any | `Nova.Hive/Dialogs/OperatorDialog.xaml` | `OperatorDialog` |
| 47 | ProcedureDialog | Opened by a planned downtime that records a part | Signed in | `Nova.Hive/Dialogs/ProcedureDialog.xaml` | `ProcedureDialog` |
| 48 | ChoiceDialog | Opened when one value of a list is needed | Signed in | `Nova.Hive/Dialogs/ChoiceDialog.xaml` | `ChoiceDialog` |

Small shared controls (not screens) are in `Nova.Wpf.UI`: `AudioIcon`, `StatTile`, `StatusIndicator`, `Logo`. See section 27.

### 9.1 Which screen is inside which

```text
MainWindow
 └─ AudioShellView
     ├─ Home      AudioHomeView
     ├─ Alarm     AudioAlarmView
     ├─ Config    AudioConfigView
     │   ├─ Machine Configs  SettingsView
     │   │   ├─ Device Settings       DeviceSettingsView
     │   │   ├─ I/O Diagnostics       DigitalIoView
     │   │   ├─ Axis Configuration    AxisParametersView (axis table, TCP/IP, serial)
     │   │   └─ SFC & PDCA Settings   AeLimitsView (CPK, GRR)
     │   ├─ Recipe           RecipeView (GantryRecipeView, RobotRecipeView)
     │   └─ Calibration      CalibrationView (9-Point, 5-Axis, Camera Needle,
     │                       Needle Module, Static & Dynamic, Camera, Robot)
     ├─ Data      AudioDataView (I/O, Tossing, Yield, Glue, Health, Axis)
     ├─ Vision    AudioVisionView
     └─ Setting   AudioSettingsView
         ├─ General, Access Control, Door Lock, Valve Model, HIVE Control, Picture Qty,
         │  Maintenance, Checklist, RMS, Early Warning, PDATA Mapping, Hash Key,
         │  Config Description, Localization      (panels inside AudioSettingsView)
         ├─ Manual   ManualView (13 device tabs)
         ├─ CNC      CncTabView (seven views, among them CNCRecipeView)
         └─ Log      LogTabView
```

---

## 10. Screen-by-Screen Implementation

One card per screen. The table of all its controls is in section 36 (link in each card).

How to read a card:

- **Starts and refreshes** lists the methods that run when the screen appears, disappears or refreshes.
- **Needs** lists what the constructor receives from the container.
- **Messages** are texts from the code, as far as they start with fixed text (four at most).
- **Layout** gives the row heights and column widths of the first grid in the file. `*` means "the rest of the space".

### 10.0 Validation and errors on every screen

- A wrong input is refused with `IDialogService.ShowWarning`, and nothing is written.
- A failed PLC or file action is shown with `ShowError` and the text of the exception.
- A value the PLC does not give is shown as a dash or with a reason.

### 10.1 AudioShellView

**Purpose.** The indicator bar on top (page icons, SKU plate, Start / Pause / Stop, access level and HIVE chips) and the page below it.

| Point | Detail |
|---|---|
| Open it | Always, after start. Access: Any |
| Files | `Nova.Wpf.App/Views/Shells/AudioShellView.xaml`, `Nova.Wpf.App/Views/Shells/AudioShellView.xaml.cs` |
| Class behind it | `AudioShellViewModel` in `Nova.ViewModels/Shells/AudioShellViewModel.cs` |
| Needs (constructor) | `INavigationService`, `IAppSession`, `IMachineOrchestrator`, `IStationProfileService`, `IDialogService`, `IActiveAlarmService`, `IHiveStatePrompt`, `IHomingService`, `IRmsSyncService`, `IHiveControl` |
| Child views and controls | `AudioIcon`. Every named control: table [36.47](#3647-audioshellview). |
| Starts and refreshes | `OnAccessLevelChanged()` |
| Code-behind events | none |
| Live PLC data | `GVL_Module.eStationState` (machine state behind Start / Pause / Stop) |
| Messages it can show | "HIVE is not running on this machine, so the state cannot be changed. "; "Homing is in progress. Wait for it to finish before leaving this screen." |
| Layout | first grid with rows Auto / *; first grid with columns Auto / * / Auto |

### 10.2 AuthShellView

**Purpose.** The older login shell.

| Point | Detail |
|---|---|
| Open it | Not opened today: `MainWindowViewModel` shows `AudioShellViewModel`; the template is still mapped. Access: - |
| Files | `Nova.Wpf.App/Views/Shells/AuthShellView.xaml`, `Nova.Wpf.App/Views/Shells/AuthShellView.xaml.cs` |
| Class behind it | `AuthShellViewModel` in `Nova.ViewModels/Shells/AuthShellViewModel.cs` |
| Needs (constructor) | `LoginViewModel`, `loginViewModel` |
| Child views and controls | standard WPF controls only. No control with a command or binding of its own. |
| Starts and refreshes | property bindings only |
| Code-behind events | none |
| Live PLC data | none directly |
| Messages it can show | none of its own |
| Layout | stacked panels |

### 10.3 LoginView

**Purpose.** Badge login, and the second person's verification.

| Point | Detail |
|---|---|
| Open it | Click the access level chip, or a page that needs a login. Access: Any |
| Files | `Nova.Wpf.App/Views/Auth/LoginView.xaml`, `Nova.Wpf.App/Views/Auth/LoginView.xaml.cs` |
| Class behind it | `LoginViewModel` in `Nova.ViewModels/Auth/LoginViewModel.cs` |
| Needs (constructor) | `IAccessControlService`, `IAppSession`, `IAccessLog` |
| Child views and controls | standard WPF controls only. Every named control: table [36.13](#3613-loginview). |
| Starts and refreshes | property bindings only |
| Code-behind events | `LoginView_Loaded`, `LoginView_Unloaded`, `OnPreviewTextInput`, `OnPreviewKeyDown` |
| Live PLC data | none directly |
| Messages it can show | none of its own |
| Layout | first grid with rows Auto / Auto / Auto; first grid with columns Auto / * |

### 10.4 AudioHomeView

**Purpose.** State Changes chart, Error Statistics, I/O Summary, Parameter Dashboard, connection links and sensors.

| Point | Detail |
|---|---|
| Open it | Indicator bar > Home. Access: Any |
| Files | `Nova.Wpf.App/Views/Pages/Audio/AudioHomeView.xaml`, `Nova.Wpf.App/Views/Pages/Audio/AudioHomeView.xaml.cs` |
| Class behind it | `AudioHomeViewModel` in `Nova.ViewModels/Pages/Home/AudioHomeViewModel.Dashboard.cs` and 2 partial files |
| Needs (constructor) | `IAppSession`, `IMachineOrchestrator`, `IStationProfileService`, `IConnectionStatusService`, `ILogFolderService`, `IDialogService`, `INavigationService`, `IProductionRepository`, `IAlarmLogRepository`, `IHiveStateHistory`, `IMachineSettingsService`, `IParameterValueSource`, `IDispenserDataService`, `IEnumerable`, `IServiceLinkStatus`, `ISensorService`, `IAccessLog`, `IErrorCodeCatalog` |
| Child views and controls | standard WPF controls only. Every named control: table [36.19](#3619-audiohomeview). |
| Starts and refreshes | `OnNavigatedTo()`, `OnNavigatedFrom()`, `OnAccessLevelChanged()` |
| Code-behind events | none |
| Live PLC data | connection states, digital inputs, `Parameters` (blank in the map) |
| Messages it can show | "Level 2 or Level 3 is needed to disable or enable a sensor."; "The request could not be sent: "; "The machine refused to " |
| Layout | first grid with rows * / *; first grid with columns 2* / 1*; 10 cards |

### 10.5 AudioAlarmView

**Purpose.** Alarm history from the database, with filters and CSV export.

| Point | Detail |
|---|---|
| Open it | Indicator bar > Alarm. Access: Any |
| Files | `Nova.Wpf.App/Views/Pages/Audio/AudioAlarmView.xaml`, `Nova.Wpf.App/Views/Pages/Audio/AudioAlarmView.xaml.cs` |
| Class behind it | `AudioAlarmViewModel` in `Nova.ViewModels/Pages/Alarm/AudioAlarmViewModel.cs` |
| Needs (constructor) | `IAppSession`, `IAlarmLogRepository`, `ICsvExportService`, `IDialogService`, `IErrorCodeCatalog` |
| Child views and controls | standard WPF controls only. Every named control: table [36.16](#3616-audioalarmview). |
| Starts and refreshes | `OnNavigatedTo()`, `OnAccessLevelChanged()` |
| Code-behind events | none |
| Live PLC data | none directly |
| Messages it can show | "CSV export is not available on this machine." |
| Layout | first grid with rows Auto / * / *; first grid with columns Auto / Auto / Auto / Auto / Auto / Auto / *; 4 cards |

### 10.6 AudioConfigView

**Purpose.** Three sections: Machine Configs, Recipe, Calibration, and the Spec Limits.

| Point | Detail |
|---|---|
| Open it | Indicator bar > Config. Access: Level 2 (Recipe and Calibration: Level 3) |
| Files | `Nova.Wpf.App/Views/Pages/Audio/AudioConfigView.xaml`, `Nova.Wpf.App/Views/Pages/Audio/AudioConfigView.xaml.cs` |
| Class behind it | `AudioConfigViewModel` in `Nova.ViewModels/Pages/Config/AudioConfigViewModel.cs` |
| Needs (constructor) | `IAppSession`, `IMachineSettingsService`, `IDialogService`, `PageViewModel` |
| Child views and controls | standard WPF controls only. Every named control: table [36.17](#3617-audioconfigview). |
| Starts and refreshes | `OnNavigatedTo()`, `OnNavigatedFrom()`, `OnAccessLevelChanged()` |
| Code-behind events | none |
| Live PLC data | none directly |
| Messages it can show | "The spec limits could not be saved: " |
| Layout | first grid with rows Auto / Auto / *; first grid with columns 2* / 1*; 2 cards |

### 10.7 SettingsView

**Purpose.** The configuration tree: Device Settings, I/O Diagnostics, Axis Configuration Settings, SFC & PDCA Settings.

| Point | Detail |
|---|---|
| Open it | Config > Machine Configs. Access: Level 2 |
| Files | `Nova.Wpf.App/Views/Pages/Settings/SettingsView.xaml`, `Nova.Wpf.App/Views/Pages/Settings/SettingsView.xaml.cs` |
| Class behind it | `SettingsViewModel` in `Nova.ViewModels/Pages/Config/MachineConfigs/SettingsViewModel.cs` |
| Needs (constructor) | `IDialogService`, `IMachineSettingsService`, `IDigitalIOService`, `IMachineContext`, `IMachineOrchestrator`, `ICsvExportService`, `IMachineModeLink` |
| Child views and controls | `DeviceSettingsView`, `DigitalIoView`, `AxisParametersView`, `SettingsGroupView`. Every named control: table [36.46](#3646-settingsview). |
| Starts and refreshes | `OnNavigatedTo()`, `OnNavigatedFrom()` |
| Code-behind events | none |
| Live PLC data | none directly |
| Messages it can show | none of its own |
| Layout | stacked panels |

### 10.8 SettingsGroupView

**Purpose.** Shows a second row of tabs.

| Point | Detail |
|---|---|
| Open it | Config > Machine Configs, a tab that holds sub-tabs. Access: Level 2 |
| Files | `Nova.Wpf.App/Views/Pages/Settings/SettingsGroupView.xaml`, `Nova.Wpf.App/Views/Pages/Settings/SettingsGroupView.xaml.cs` |
| Class behind it | `SettingsGroupViewModel` in `Nova.ViewModels/Pages/Config/MachineConfigs/SettingsGroupViewModel.cs` |
| Needs (constructor) | `TabItemViewModel` |
| Child views and controls | `AeLimitsView`. Every named control: table [36.45](#3645-settingsgroupview). |
| Starts and refreshes | property bindings only |
| Code-behind events | none |
| Live PLC data | none directly |
| Messages it can show | none of its own |
| Layout | stacked panels |

### 10.9 DeviceSettingsView

**Purpose.** Machine mode, bypass switches and maintenance stations, sent to the PLC on Save.

| Point | Detail |
|---|---|
| Open it | Config > Machine Configs > Device Settings. Access: Level 2 |
| Files | `Nova.Wpf.App/Views/Pages/Settings/DeviceSettingsView.xaml`, `Nova.Wpf.App/Views/Pages/Settings/DeviceSettingsView.xaml.cs` |
| Class behind it | `DeviceSettingsViewModel` in `Nova.ViewModels/Pages/Config/MachineConfigs/DeviceSettingsViewModel.cs` |
| Needs (constructor) | `IMachineContext`, `IMachineOrchestrator`, `IDialogService`, `IMachineModeLink` |
| Child views and controls | standard WPF controls only. Every named control: table [36.43](#3643-devicesettingsview). |
| Starts and refreshes | property bindings only |
| Code-behind events | none |
| Live PLC data | `MAIN.runmode.*`, bypass BOOLs |
| Messages it can show | "Device Settings are not wired to the PLC in this build, so nothing was changed."; "Select a machine mode first."; "Select Station 1, Station 2 or both for Maintenance Mode."; "Nothing was changed: " |
| Layout | first grid with rows Auto / *; first grid with columns * / Auto; 4 cards |

### 10.10 DigitalIoView

**Purpose.** Every digital input, and every output with a switch to force it.

| Point | Detail |
|---|---|
| Open it | Config > Machine Configs > I/O Diagnostics. Access: Level 2 |
| Files | `Nova.Wpf.App/Views/Pages/Settings/DigitalIoView.xaml`, `Nova.Wpf.App/Views/Pages/Settings/DigitalIoView.xaml.cs` |
| Class behind it | `DigitalIoViewModel` in `Nova.ViewModels/Pages/Config/MachineConfigs/DigitalIoViewModel.cs` |
| Needs (constructor) | `IDigitalIOService` |
| Child views and controls | `StatusIndicator`. Every named control: table [36.44](#3644-digitalioview). |
| Starts and refreshes | `Activate()`, `Deactivate()` |
| Code-behind events | none |
| Live PLC data | `GVL_Inputs.Inputs`, `GVL_Outputs.Outputs`, read every 200 ms |
| Messages it can show | none of its own |
| Layout | first grid with columns * / Auto / Auto; 2 cards |

### 10.11 AxisParametersView

**Purpose.** Host of the axis table and the TCP/IP and serial grids.

| Point | Detail |
|---|---|
| Open it | Config > Machine Configs > Axis Configuration Settings. Access: Level 2 |
| Files | `Nova.Wpf.App/Views/Pages/Settings/AxisParametersView.xaml`, `Nova.Wpf.App/Views/Pages/Settings/AxisParametersView.xaml.cs` |
| Class behind it | `AxisConfigurationViewModel` in `Nova.ViewModels/Pages/Config/MachineConfigs/AxisConfigurationViewModel.cs` |
| Needs (constructor) | `IMachineSettingsService`, `IDialogService` |
| Child views and controls | `AxisConfigurationTableView`, `ConnectionGridView`. Every named control: table [36.41](#3641-axisparametersview). |
| Starts and refreshes | property bindings only |
| Code-behind events | none |
| Live PLC data | none directly |
| Messages it can show | none of its own |
| Layout | stacked panels |

### 10.12 AxisConfigurationTableView

**Purpose.** The servos of `Data\Servos.json` with Edit and Save.

| Point | Detail |
|---|---|
| Open it | Config > Machine Configs > Axis Configuration Settings, first sub-tab. Access: Level 2 |
| Files | `Nova.Wpf.App/Views/Pages/Settings/AxisConfigurationTableView.xaml`, `Nova.Wpf.App/Views/Pages/Settings/AxisConfigurationTableView.xaml.cs` |
| Class behind it | `AxisConfigurationTableViewModel` in `Nova.ViewModels/Pages/Config/MachineConfigs/AxisConfigurationViewModel.cs` |
| Needs (constructor) | `IMachineSettingsService`, `IDialogService` |
| Child views and controls | standard WPF controls only. Every named control: table [36.40](#3640-axisconfigurationtableview). |
| Starts and refreshes | property bindings only |
| Code-behind events | none |
| Live PLC data | none directly |
| Messages it can show | "Axis parameter table is empty."; "Please correct invalid values before saving." |
| Layout | stacked panels |

### 10.13 ConnectionGridView

**Purpose.** Addresses of the TCP and serial devices.

| Point | Detail |
|---|---|
| Open it | Config > Machine Configs > Axis Configuration Settings, TCP/IP and Serial sub-tabs. Access: Level 2 |
| Files | `Nova.Wpf.App/Views/Pages/Settings/ConnectionGridView.xaml`, `Nova.Wpf.App/Views/Pages/Settings/ConnectionGridView.xaml.cs` |
| Class behind it | `ConnectionGridViewModel` in `Nova.ViewModels/Pages/Config/MachineConfigs/ConnectionGridViewModel.cs` |
| Needs (constructor) | `IMachineSettingsService`, `IDialogService` |
| Child views and controls | standard WPF controls only. Every named control: table [36.42](#3642-connectiongridview). |
| Starts and refreshes | property bindings only |
| Code-behind events | none |
| Live PLC data | none directly |
| Messages it can show | "Please correct invalid values before saving." |
| Layout | stacked panels |

### 10.14 AeLimitsView

**Purpose.** Limit tables for CPK and GRR with search, pages, Edit, Save, export.

| Point | Detail |
|---|---|
| Open it | Config > Machine Configs > SFC & PDCA Settings. Access: Level 2 |
| Files | `Nova.Wpf.App/Views/Pages/Settings/AeLimitsView.xaml`, `Nova.Wpf.App/Views/Pages/Settings/AeLimitsView.xaml.cs` |
| Class behind it | `AeLimitsViewModel` in `Nova.ViewModels/Pages/Config/MachineConfigs/AeLimitsViewModel.cs` |
| Needs (constructor) | `IMachineSettingsService`, `IDialogService`, `ICsvExportService` |
| Child views and controls | standard WPF controls only. Every named control: table [36.39](#3639-aelimitsview). |
| Starts and refreshes | `Refresh()` |
| Code-behind events | none |
| Live PLC data | none directly |
| Messages it can show | "Please correct invalid values before saving."; "Export is not available: no export service is configured."; "There is nothing to export." |
| Layout | first grid with columns Auto / * / Auto |

### 10.15 RecipeView

**Purpose.** Host of the Gantry and Robot tabs.

| Point | Detail |
|---|---|
| Open it | Config > Recipe. Access: Level 3 |
| Files | `Nova.Wpf.App/Views/Pages/Recipe/RecipeView.xaml`, `Nova.Wpf.App/Views/Pages/Recipe/RecipeView.xaml.cs` |
| Class behind it | `RecipeViewModel` in `Nova.ViewModels/Pages/Config/Recipe/RecipeViewModel.cs` |
| Needs (constructor) | `IRecipeService`, `IDialogService`, `IAxisService`, `IAxisMonitorService`, `ILoadCellMonitorService`, `IPlcRecipeService`, `IMachineOrchestrator`, `IRmsSyncService` |
| Child views and controls | `GantryRecipeView`, `RobotRecipeView`. Every named control: table [36.37](#3637-recipeview). |
| Starts and refreshes | `OnNavigatedTo()`, `OnNavigatedFrom()` |
| Code-behind events | none |
| Live PLC data | none directly |
| Messages it can show | none of its own |
| Layout | stacked panels |

### 10.16 GantryRecipeView

**Purpose.** Taught positions of a gantry: jog, move, teach, save to file and PLC.

| Point | Detail |
|---|---|
| Open it | Config > Recipe > Gantry. Access: Level 3; refused while auto runs |
| Files | `Nova.Wpf.App/Views/Pages/Recipe/GantryRecipeView.xaml`, `Nova.Wpf.App/Views/Pages/Recipe/GantryRecipeView.xaml.cs` |
| Class behind it | `GantryRecipeViewModel` in `Nova.ViewModels/Pages/Config/Recipe/GantryRecipeViewModel.cs` |
| Needs (constructor) | `IRecipeService`, `IDialogService`, `IAxisService`, `IAxisMonitorService`, `ILoadCellMonitorService`, `IPlcRecipeService`, `IMachineOrchestrator` |
| Child views and controls | standard WPF controls only. Every named control: table [36.36](#3636-gantryrecipeview). |
| Starts and refreshes | `Activate()`, `Deactivate()` |
| Code-behind events | `RecipeGrid_LayoutUpdated`, `RecipeGrid_ScrollChanged`, `JogXPositive_PreviewMouseDown`, `JogXNegative_PreviewMouseDown`, `JogYPositive_PreviewMouseDown`, `JogYNegative_PreviewMouseDown`, `JogZPositive_PreviewMouseDown`, `JogZNegative_PreviewMouseDown`, `JogRotateCw_PreviewMouseDown`, `JogRotateCcw_PreviewMouseDown`, `Jog_PreviewMouseUp`, `Jog_MouseLeave` |
| Live PLC data | `MAIN.servocall.servo[Id].HMI_DISPLAY` |
| Messages it can show | "The recipe table is empty: there is nothing to save."; "Please correct invalid values before saving."; "The recipe was not saved: "; "The new gantry recipe could not be shown: " |
| Layout | first grid with rows * / 240 / Auto; first grid with columns 1.1* / 1.9* / 0.9*; 6 cards |

### 10.17 RobotRecipeView

**Purpose.** Robot values, saved to file and, where mapped, to the PLC.

| Point | Detail |
|---|---|
| Open it | Config > Recipe > Robot. Access: Level 3 |
| Files | `Nova.Wpf.App/Views/Pages/Recipe/RobotRecipeView.xaml`, `Nova.Wpf.App/Views/Pages/Recipe/RobotRecipeView.xaml.cs` |
| Class behind it | `RobotRecipeViewModel` in `Nova.ViewModels/Pages/Config/Recipe/RobotRecipeViewModel.cs` |
| Needs (constructor) | `IRecipeService`, `IDialogService`, `IPlcRecipeService` |
| Child views and controls | standard WPF controls only. Every named control: table [36.38](#3638-robotrecipeview). |
| Starts and refreshes | property bindings only |
| Code-behind events | none |
| Live PLC data | none directly |
| Messages it can show | "The recipe table is empty: there is nothing to save."; "Please correct invalid values before saving."; "The new robot recipe could not be shown: " |
| Layout | stacked panels |

### 10.18 CalibrationView

**Purpose.** Manual-mode switch and the calibration tabs.

| Point | Detail |
|---|---|
| Open it | Config > Calibration. Access: Level 3 |
| Files | `Nova.Wpf.App/Views/Pages/Calibration/CalibrationView.xaml`, `Nova.Wpf.App/Views/Pages/Calibration/CalibrationView.xaml.cs` |
| Class behind it | `CalibrationViewModel` in `Nova.ViewModels/Pages/Config/Calibration/CalibrationViewModel.cs` |
| Needs (constructor) | `IDialogService`, `IEnumerable`, `TabItemViewModel`, `IMachineOrchestrator`, `IConnectionStatusService`, `IRobotIOService` |
| Child views and controls | `NinePointView`, `FiveAxisView`, `CameraNeedleView`, `NeedleModuleView`, `StaticDynamicView`, `CalibrationDeviceView`. Every named control: table [36.25](#3625-calibrationview). |
| Starts and refreshes | `OnNavigatedTo()`, `OnNavigatedFrom()` |
| Code-behind events | none |
| Live PLC data | none directly |
| Messages it can show | "Manual mode cannot be taken while the auto sequence is running. Stop the machine first." |
| Layout | first grid with rows Auto / * |

### 10.19 NinePointView

**Purpose.** Taught position per station, kept in the PLC; runs the PLC's NinePoint program. Event-based page (section 39).

| Point | Detail |
|---|---|
| Open it | Config > Calibration > 9-Point. Access: Level 3 |
| Files | `Nova.Wpf.App/Calibrations/NinePoint/NinePointView.xaml`, `Nova.Wpf.App/Calibrations/NinePoint/NinePointView.xaml.cs` |
| Class behind it | None: event-based page, all code in `NinePointView.xaml.cs`. `NinePointTab` is an empty marker |
| Needs (constructor) | `App.Plc`, `App.PlcLive`, `App.Dialog`, `App.Machine` (static, section 39.3) |
| Child views and controls | standard WPF controls only. Every named control: table [36.11](#3611-ninepointview). |
| Starts and refreshes | PLC values: `Shown`, `Hidden`, `ShowStatus`; taught position: `ReadPosition` |
| Code-behind events | `PlcValueChanged`, `PlcLiveChanged`, `EditButton_Click`, `CancelButton_Click`, `SaveButton_Click`, `StartButton_Click`, `StopButton_Click`, `ResetButton_Click`, `StationBox_SelectionChanged` |
| Live PLC data | `GVL_NinePoint.stStatus`, `GVL_NinePoint.nStation`, `MAIN.runmode.eMode` |
| Messages it can show | Questions before Start, the PLC's fail reason, and why a save or a start failed |
| Layout | stacked panels |

### 10.20 FiveAxisView

**Purpose.** Translation and rotation tables; the one sequence that the HMI runs itself.

| Point | Detail |
|---|---|
| Open it | Config > Calibration > 5-Axis. Access: Level 3 |
| Files | `Nova.Wpf.App/Calibrations/FiveAxis/FiveAxisView.xaml`, `Nova.Wpf.App/Calibrations/FiveAxis/FiveAxisView.xaml.cs` |
| Class behind it | `FiveAxisCalibrationTab` in `Nova.Wpf.App/Calibrations/FiveAxis/FiveAxisCalibrationTab.cs` |
| Needs (constructor) | `TwincatPlcConnection`, `PlcSubscriptions`, `IDialogService` |
| Child views and controls | standard WPF controls only. Every named control: table [36.9](#369-fiveaxisview). |
| Starts and refreshes | `Activate()`, `Deactivate()` |
| Code-behind events | none |
| Live PLC data | none on screen; the run reads `PlcToUi` ACS positions |
| Messages it can show | "The positions could not be saved: "; "The plate spacing must be a number above 0 (mm)."; "The image width and height must be whole numbers above 0 (pixels)."; "The setup could not be saved: " |
| Layout | first grid with columns 2* / 12 / 3* |

### 10.21 CameraNeedleView

**Purpose.** Glue and vision points per station; Edit and Save only.

| Point | Detail |
|---|---|
| Open it | Config > Calibration > Camera Needle. Access: Level 3 |
| Files | `Nova.Wpf.App/Calibrations/CameraNeedle/CameraNeedleView.xaml`, `Nova.Wpf.App/Calibrations/CameraNeedle/CameraNeedleView.xaml.cs` |
| Class behind it | `CameraNeedleCalibration` in `Nova.Wpf.App/Calibrations/CameraNeedle/CameraNeedleCalibration.cs` |
| Needs (constructor) | `TwincatPlcConnection`, `IDialogService` |
| Child views and controls | standard WPF controls only. Every named control: table [36.8](#368-cameraneedleview). |
| Starts and refreshes | property bindings only |
| Code-behind events | none |
| Live PLC data | none directly |
| Messages it can show | "The positions could not be saved: "; "Saved. Not written to the PLC: it has no teach table for this calibration "; "Saved and written to the PLC."; "Saved, but not written to the PLC: " |
| Layout | stacked panels |

### 10.22 NeedleModuleView

**Purpose.** X / Y / Z per station; Edit and Save only.

| Point | Detail |
|---|---|
| Open it | Config > Calibration > Needle Module. Access: Level 3 |
| Files | `Nova.Wpf.App/Calibrations/NeedleModule/NeedleModuleView.xaml`, `Nova.Wpf.App/Calibrations/NeedleModule/NeedleModuleView.xaml.cs` |
| Class behind it | `NeedleModuleCalibration` in `Nova.Wpf.App/Calibrations/NeedleModule/NeedleModuleCalibration.cs` |
| Needs (constructor) | `TwincatPlcConnection`, `IDialogService` |
| Child views and controls | standard WPF controls only. Every named control: table [36.10](#3610-needlemoduleview). |
| Starts and refreshes | property bindings only |
| Code-behind events | none |
| Live PLC data | none directly |
| Messages it can show | "The positions could not be saved: "; "Saved. Not written to the PLC: it has no teach table for this calibration "; "Saved and written to the PLC."; "Saved, but not written to the PLC: " |
| Layout | stacked panels |

### 10.23 StaticDynamicView

**Purpose.** Static or Dynamic, iteration, Start / End / Stop and live status. Event-based page (section 39).

| Point | Detail |
|---|---|
| Open it | Config > Calibration > Static & Dynamic. Access: Level 3 |
| Files | `Nova.Wpf.App/Calibrations/StaticDynamic/StaticDynamicView.xaml`, `Nova.Wpf.App/Calibrations/StaticDynamic/StaticDynamicView.xaml.cs` |
| Class behind it | None: event-based page, all code in `StaticDynamicView.xaml.cs`. `StaticDynamicTab` is an empty marker |
| Needs (constructor) | `App.Plc`, `App.PlcLive`, `App.Dialog`, `App.Machine` (static, section 39.3) |
| Child views and controls | standard WPF controls only. Every named control: table [36.12](#3612-staticdynamicview). |
| Starts and refreshes | PLC values: `Shown`, `Hidden`, `ShowStatus` |
| Code-behind events | `PlcValueChanged`, `PlcLiveChanged`, `StartButton_Click`, `EndButton_Click`, `StopButton_Click` |
| Live PLC data | `GVL_StaticDynamic` (list in section 39.9), `MAIN.runmode.eMode` |
| Messages it can show | Question before Start, a wrong iteration number, and why a start failed |
| Layout | first grid with rows Auto / Auto; first grid with columns 130 / * |

### 10.24 CalibrationDeviceView

**Purpose.** The Manual device panels, hosted here.

| Point | Detail |
|---|---|
| Open it | Config > Calibration > Camera, Robot. Access: Level 3 |
| Files | `Nova.Wpf.App/Views/Pages/Calibration/CalibrationDeviceView.xaml`, `Nova.Wpf.App/Views/Pages/Calibration/CalibrationDeviceView.xaml.cs` |
| Class behind it | `CalibrationDeviceViewModel` in `Nova.ViewModels/Pages/Config/Calibration/CalibrationDeviceViewModel.cs` |
| Needs (constructor) | `IConnectionStatusService`, `IRobotIOService` |
| Child views and controls | standard WPF controls only. Every named control: table [36.24](#3624-calibrationdeviceview). |
| Starts and refreshes | `Activate()`, `Deactivate()`, `Refresh()` |
| Code-behind events | none |
| Live PLC data | none directly |
| Messages it can show | none of its own |
| Layout | stacked panels |

### 10.25 AudioDataView

**Purpose.** I/O, Tossing, Yield, Glue, Health and Axis tabs with the unit table.

| Point | Detail |
|---|---|
| Open it | Indicator bar > Data. Access: Any (editing: Level 2 and 3) |
| Files | `Nova.Wpf.App/Views/Pages/Audio/AudioDataView.xaml`, `Nova.Wpf.App/Views/Pages/Audio/AudioDataView.xaml.cs` |
| Class behind it | `AudioDataViewModel` in `Nova.ViewModels/Pages/Data/AudioDataViewModel.Axis.cs` and 4 partial files |
| Needs (constructor) | `IAppSession`, `IProductionRepository`, `ICsvExportService`, `IDialogService`, `IDispenserDataService`, `IAccessLog`, `ICoordinateDataSource` |
| Child views and controls | standard WPF controls only. Every named control: table [36.18](#3618-audiodataview). |
| Starts and refreshes | `OnNavigatedTo()`, `OnAccessLevelChanged()`, `RefreshAsync()` |
| Code-behind events | none |
| Live PLC data | none directly |
| Messages it can show | "CSV export is not available on this machine." |
| Layout | first grid with rows Auto / *; first grid with columns * / Auto; 17 cards |

### 10.26 AudioVisionView

**Purpose.** The newest images of the vision folder.

| Point | Detail |
|---|---|
| Open it | Indicator bar > Vision. Access: Any |
| Files | `Nova.Wpf.App/Views/Pages/Audio/AudioVisionView.xaml`, `Nova.Wpf.App/Views/Pages/Audio/AudioVisionView.xaml.cs` |
| Class behind it | `AudioVisionViewModel` in `Nova.ViewModels/Pages/Vision/AudioVisionViewModel.cs` |
| Needs (constructor) | `IAppSession`, `ICcdImageSource` |
| Child views and controls | standard WPF controls only. Every named control: table [36.21](#3621-audiovisionview). |
| Starts and refreshes | `Refresh()` |
| Code-behind events | none |
| Live PLC data | none directly |
| Messages it can show | none of its own |
| Layout | first grid with rows Auto / * / Auto; first grid with columns 260 / *; 2 cards |

### 10.27 AudioSettingsView

**Purpose.** General and every Setting tab drawn in one view, one panel per tab.

| Point | Detail |
|---|---|
| Open it | Indicator bar > Setting. Access: Signed in (some tabs need Level 2 or 3) |
| Files | `Nova.Wpf.App/Views/Pages/Audio/AudioSettingsView.xaml`, `Nova.Wpf.App/Views/Pages/Audio/AudioSettingsView.xaml.cs` |
| Class behind it | `AudioSettingsViewModel` in `Nova.ViewModels/Pages/Setting/AudioSettingsViewModel.cs` |
| Needs (constructor) | `IAppSession`, `IStationProfileService`, `IMachineIdentityService`, `IDialogService`, `IAccessControlAdmin`, `IAccessControlService`, `IFileDialogService`, `IAccessLog`, `IConsumableStore`, `IHiveControl`, `IBadgePrompt`, `IPictureQuantityCheck`, `IHashKeyService`, `IMesClient`, `IPdataMappingService`, `ManualViewModel`, `IHomingService`, `IMachineOrchestrator`, `ILocalizationEditorService`, `ILocalizationService`, `IDescriptionService` |
| Child views and controls | `LogTabView`, `CncTabView`. Every named control: table [36.20](#3620-audiosettingsview). |
| Starts and refreshes | `OnNavigatedTo()`, `OnNavigatedFrom()`, `OnAccessLevelChanged()` |
| Code-behind events | none |
| Live PLC data | Door Lock tab: `GVL_Outputs.Outputs[i]` |
| Messages it can show | "No station profile is configured on this machine."; "The settings could not be saved: "; "Save or revert the General changes first, then open Change Config."; "The hardware configuration could not be saved: " |
| Layout | first grid with rows Auto / *; first grid with columns Auto / *; 21 cards |

### 10.28 ManualView

**Purpose.** Host of the 13 manual device tabs; holds the PLC in manual mode while shown.

| Point | Detail |
|---|---|
| Open it | Setting > Manual. Access: Signed in |
| Files | `Nova.Wpf.App/Views/Pages/Manual/ManualView.xaml`, `Nova.Wpf.App/Views/Pages/Manual/ManualView.xaml.cs` |
| Class behind it | `ManualViewModel` in `Nova.ViewModels/Pages/Manual/ManualViewModel.cs` |
| Needs (constructor) | `IAxisService`, `IAxisMonitorService`, `IStepperService`, `IDigitalIOService`, `ICylinderService`, `IVacuumService`, `ICommDeviceService`, `IDialogService`, `IMachineSettingsService`, `IConnectionStatusService`, `IRobotIOService`, `IRunningLogService`, `IActiveAlarmService`, `IThirdPartyDevices` |
| Child views and controls | `AxisControlView`, `StepperControlView`, `CylinderControlView`, `VacuumControlView`, `CameraControlView`, `ConsoleDeviceView`, `PlcDevicePanelView`, `RobotControlView`. Every named control: table [36.30](#3630-manualview). |
| Starts and refreshes | `OnNavigatedTo()`, `OnNavigatedFrom()` |
| Code-behind events | none |
| Live PLC data | none directly |
| Messages it can show | none of its own |
| Layout | stacked panels |

### 10.29 AxisControlView

**Purpose.** Enable, home, jog, move and live status of one servo.

| Point | Detail |
|---|---|
| Open it | Setting > Manual > Axis. Access: Signed in |
| Files | `Nova.Wpf.App/Views/Pages/Manual/AxisControlView.xaml`, `Nova.Wpf.App/Views/Pages/Manual/AxisControlView.xaml.cs` |
| Class behind it | `AxisControlViewModel` in `Nova.ViewModels/Pages/Manual/Axis/AxisControlViewModel.cs` |
| Needs (constructor) | `IAxisService`, `IAxisMonitorService`, `IDialogService`, `IMachineSettingsService` |
| Child views and controls | standard WPF controls only. Every named control: table [36.26](#3626-axiscontrolview). |
| Starts and refreshes | `Activate()`, `Deactivate()` |
| Code-behind events | `JogForward_PreviewMouseDown`, `JogReverse_PreviewMouseDown`, `Jog_PreviewMouseUp`, `Jog_MouseLeave`, `Button_Click` |
| Live PLC data | `MAIN.servocall.servo[Id].HMI_DISPLAY` (selected axis) |
| Messages it can show | "Point to point completed: " |
| Layout | first grid with rows Auto / Auto / Auto / Auto; first grid with columns 1.5* / 1* |

### 10.30 StepperControlView

**Purpose.** Enable, forward, reverse, stop and velocity of one stepper.

| Point | Detail |
|---|---|
| Open it | Setting > Manual > IO Stepper. Access: Signed in |
| Files | `Nova.Wpf.App/Views/Pages/Manual/StepperControlView.xaml`, `Nova.Wpf.App/Views/Pages/Manual/StepperControlView.xaml.cs` |
| Class behind it | `StepperControlViewModel` in `Nova.ViewModels/Pages/Manual/Stepper/StepperControlViewModel.cs` |
| Needs (constructor) | `IStepperService`, `IAxisMonitorService`, `IDialogService` |
| Child views and controls | `StatusIndicator`. Every named control: table [36.33](#3633-steppercontrolview). |
| Starts and refreshes | `Activate()`, `Deactivate()` |
| Code-behind events | none |
| Live PLC data | `MAIN.steppercall.stepperdata[Id].status` (selected stepper) |
| Messages it can show | "Enable the stepper first (the Enable switch)."; "Please enter a velocity greater than 0 and up to " |
| Layout | first grid with rows Auto / *; first grid with columns 1.6* / 1*; 2 cards |

### 10.31 CylinderControlView

**Purpose.** One card per cylinder with Extend and Retract.

| Point | Detail |
|---|---|
| Open it | Setting > Manual > Cylinder. Access: Signed in |
| Files | `Nova.Wpf.App/Views/Pages/Manual/CylinderControlView.xaml`, `Nova.Wpf.App/Views/Pages/Manual/CylinderControlView.xaml.cs` |
| Class behind it | `CylinderControlViewModel` in `Nova.ViewModels/Pages/Manual/Cylinder/CylinderControlViewModel.cs` |
| Needs (constructor) | `ICylinderService`, `IDigitalIOService` |
| Child views and controls | standard WPF controls only. Every named control: table [36.29](#3629-cylindercontrolview). |
| Starts and refreshes | `Activate()`, `Deactivate()` |
| Code-behind events | none |
| Live PLC data | `MAIN.cylindercall.CylinderData[Id].in` (every cylinder) |
| Messages it can show | none of its own |
| Layout | first grid with rows Auto / {DynamicResource Nova.Row.Height} / Auto / {DynamicResource Nova.Row.Height}; first grid with columns Auto / Auto / Auto / Auto / Auto / * |

### 10.32 VacuumControlView

**Purpose.** Vacuum, blow and off of one unit.

| Point | Detail |
|---|---|
| Open it | Setting > Manual > Vacuum. Access: Signed in |
| Files | `Nova.Wpf.App/Views/Pages/Manual/VacuumControlView.xaml`, `Nova.Wpf.App/Views/Pages/Manual/VacuumControlView.xaml.cs` |
| Class behind it | `VacuumControlViewModel` in `Nova.ViewModels/Pages/Manual/Vacuum/VacuumControlViewModel.cs` |
| Needs (constructor) | `IVacuumService`, `IDigitalIOService` |
| Child views and controls | standard WPF controls only. Every named control: table [36.34](#3634-vacuumcontrolview). |
| Starts and refreshes | `Activate()`, `Deactivate()` |
| Code-behind events | none |
| Live PLC data | `MAIN.vaccumcall.vacuumdata[Id]` (selected unit) |
| Messages it can show | none of its own |
| Layout | first grid with rows Auto / *; first grid with columns Auto / *; 3 cards |

### 10.33 ConsoleDeviceView

**Purpose.** Connect, send, trigger and read the reply. SFC has no driver, so it lists no device.

| Point | Detail |
|---|---|
| Open it | Setting > Manual > Scanner, and SFC & PDCA. Access: Signed in |
| Files | `Nova.Wpf.App/Views/Pages/Manual/ConsoleDeviceView.xaml`, `Nova.Wpf.App/Views/Pages/Manual/ConsoleDeviceView.xaml.cs` |
| Class behind it | `ConsoleDeviceViewModel` in `Nova.ViewModels/Pages/Manual/ConsoleDevices/ConsoleDeviceViewModel.cs` |
| Needs (constructor) | nothing from the container |
| Child views and controls | standard WPF controls only. Every named control: table [36.28](#3628-consoledeviceview). |
| Starts and refreshes | `Activate()`, `Deactivate()` |
| Code-behind events | none |
| Live PLC data | `MAIN.scannercall.ScannerData[Id].status` (Scanner); SFC has no driver |
| Messages it can show | none of its own |
| Layout | first grid with rows Auto / *; first grid with columns Auto / *; 2 cards |

### 10.34 CameraControlView

**Purpose.** Connect a camera, edit the command, trigger, read the reply.

| Point | Detail |
|---|---|
| Open it | Setting > Manual > CCD. Access: Signed in |
| Files | `Nova.Wpf.App/Views/Pages/Manual/CameraControlView.xaml`, `Nova.Wpf.App/Views/Pages/Manual/CameraControlView.xaml.cs` |
| Class behind it | `CameraControlViewModel` in `Nova.ViewModels/Pages/Manual/Camera/CameraControlViewModel.cs` |
| Needs (constructor) | `ICommDeviceService`, `IConnectionStatusService` |
| Child views and controls | standard WPF controls only. Every named control: table [36.27](#3627-cameracontrolview). |
| Starts and refreshes | `Activate()`, `Deactivate()` |
| Code-behind events | `Button_Click` |
| Live PLC data | `MAIN.visioncall.VisionData[Id].status` |
| Messages it can show | none of its own |
| Layout | first grid with rows Auto / *; first grid with columns Auto / *; 2 cards |

### 10.35 RobotControlView

**Purpose.** The robot's inputs and outputs.

| Point | Detail |
|---|---|
| Open it | Setting > Manual > Robot. Access: Signed in |
| Files | `Nova.Wpf.App/Views/Pages/Manual/RobotControlView.xaml`, `Nova.Wpf.App/Views/Pages/Manual/RobotControlView.xaml.cs` |
| Class behind it | `RobotControlViewModel` in `Nova.ViewModels/Pages/Manual/Robot/RobotControlViewModel.cs` |
| Needs (constructor) | `IRobotIOService` |
| Child views and controls | `StatusIndicator`. Every named control: table [36.32](#3632-robotcontrolview). |
| Starts and refreshes | `Activate()`, `Deactivate()`, `Refresh()` |
| Code-behind events | none |
| Live PLC data | `Robot{Id}_hw_IO_GVL.hwInputs` / `.hwOutputs`, read every 200 ms |
| Messages it can show | none of its own |
| Layout | first grid with rows Auto / *; first grid with columns * / Auto; 4 cards |

### 10.36 PlcDevicePanelView

**Purpose.** One view for five kinds of PLC-driven device.

| Point | Detail |
|---|---|
| Open it | Setting > Manual > Dispenser, Weighing, Vibration, Chiller, Laser. Access: Signed in |
| Files | `Nova.Wpf.App/Views/Pages/Manual/PlcDevicePanelView.xaml`, `Nova.Wpf.App/Views/Pages/Manual/PlcDevicePanelView.xaml.cs` |
| Class behind it | `PlcDevicePanelViewModel` in `Nova.ViewModels/Pages/Manual/ThirdParty/PlcDevicePanelViewModel.cs` |
| Needs (constructor) | nothing from the container |
| Child views and controls | standard WPF controls only. Every named control: table [36.31](#3631-plcdevicepanelview). |
| Starts and refreshes | `Activate()`, `Deactivate()`, `Refresh()` |
| Code-behind events | none |
| Live PLC data | the device block of `ThirdPartyDevices` in the symbol map |
| Messages it can show | none of its own |
| Layout | first grid with columns 2* / 1.4* / 1.2*; 12 cards |

### 10.37 CncTabView

**Purpose.** The CNC channels: Control, Axes, M-Codes, VE Variables, Jog & Teach, Pre- and Post-Inspection.

| Point | Detail |
|---|---|
| Open it | Setting > CNC. Access: Level 3; refused while auto runs |
| Files | `Nova.Wpf.App/Views/Pages/Audio/CncTabView.xaml`, `Nova.Wpf.App/Views/Pages/Audio/CncTabView.xaml.cs` |
| Class behind it | `CncTabViewModel` in `Nova.ViewModels/Pages/Setting/Tabs/Cnc/CncTabViewModel.cs` |
| Needs (constructor) | `ICncChannelService`, `IDialogService`, `IMachineOrchestrator`, `CNCRecipeViewModel`, `IRecipeService`, `CncPreInspectionViewModel`, `CncPostInspectionViewModel` |
| Child views and controls | `CNCRecipeView`. Every named control: table [36.22](#3622-cnctabview). |
| Starts and refreshes | `OnShown()`, `OnHidden()` |
| Code-behind events | `JogPlus_PreviewMouseDown`, `JogMinus_PreviewMouseDown`, `Jog_Release` |
| Live PLC data | `GVL_Channel_Interface.CNCData.CNC_Ch[n].PlcToUi`, `MAIN.cnccall.cnc[n].HMI_DISPLAY` |
| Messages it can show | none of its own |
| Layout | first grid with rows Auto / *; first grid with columns Auto / Auto / * / Auto; 5 cards |

### 10.38 CNCRecipeView

**Purpose.** Jog pad, live positions and the taught position table.

| Point | Detail |
|---|---|
| Open it | Setting > CNC > Jog & Teach, Pre-Inspection, Post-Inspection. Access: Level 3 |
| Files | `Nova.Wpf.App/Views/Pages/Recipe/CNCRecipeView.xaml`, `Nova.Wpf.App/Views/Pages/Recipe/CNCRecipeView.xaml.cs` |
| Class behind it | `CNCRecipeViewModel` in `Nova.ViewModels/Pages/Config/Recipe/CNCRecipeViewModel.cs` |
| Needs (constructor) | `IRecipeService`, `IDialogService`, `IAxisService`, `IAxisMonitorService`, `IPlcRecipeService`, `IMachineOrchestrator` |
| Child views and controls | standard WPF controls only. Every named control: table [36.35](#3635-cncrecipeview). |
| Starts and refreshes | `Activate()`, `Deactivate()` |
| Code-behind events | `RecipeGrid_ScrollChanged`, `RecipeGrid_LayoutUpdated`, `JogPositive_PreviewMouseDown`, `JogNegative_PreviewMouseDown`, `Jog_PreviewMouseUp`, `Jog_MouseLeave` |
| Live PLC data | the CNC axes' ACS positions |
| Messages it can show | "No CNC channel is configured in Data\\CncChannel*Recipe.csv."; "Select a position to teach."; "The PLC reports no position for "; "Please correct invalid values before saving." |
| Layout | first grid with rows Auto / * / Auto; first grid with columns Auto / *; 10 cards |

### 10.39 LogTabView

**Purpose.** Homing and Reset buttons, active alarms, running log.

| Point | Detail |
|---|---|
| Open it | Setting > Log. Access: Signed in |
| Files | `Nova.Wpf.App/Views/Pages/Audio/LogTabView.xaml`, `Nova.Wpf.App/Views/Pages/Audio/LogTabView.xaml.cs` |
| Class behind it | `LogTabViewModel` in `Nova.ViewModels/Pages/Setting/Tabs/LogTabViewModel.cs` |
| Needs (constructor) | `LogContentViewModel` |
| Child views and controls | standard WPF controls only. Every named control: table [36.23](#3623-logtabview). |
| Starts and refreshes | property bindings only |
| Code-behind events | none |
| Live PLC data | `GVL_Alarm.fbAlarmManager.aAlarms`, `MAIN.seqlog.aLog[n]` |
| Messages it can show | none of its own |
| Layout | first grid with rows Auto / *; first grid with columns 1* / 12 / 1*; 4 cards |

### 10.40 AppDialogView

**Purpose.** Every message and confirmation window.

| Point | Detail |
|---|---|
| Open it | Opened by `IDialogService`. Access: Any |
| Files | `Nova.Wpf.App/Views/Dialogs/AppDialogView.xaml`, `Nova.Wpf.App/Views/Dialogs/AppDialogView.xaml.cs` |
| Class behind it | `AppDialogView` in `Nova.Wpf.App/Views/Dialogs/AppDialogView.xaml.cs` |
| Needs (constructor) | nothing from the container |
| Child views and controls | standard WPF controls only. Every named control: table [36.14](#3614-appdialogview). |
| Starts and refreshes | property bindings only |
| Code-behind events | `OnPrimaryClick`, `OnSecondaryClick` |
| Live PLC data | none directly |
| Messages it can show | none of its own |
| Layout | first grid with rows Auto / Auto / Auto |

### 10.41 GlueAlertWindow

**Purpose.** One glue or nozzle warning.

| Point | Detail |
|---|---|
| Open it | Opened by `GlueWarningMonitor`. Access: Any |
| Files | `Nova.Wpf.App/Views/Dialogs/GlueAlertWindow.xaml`, `Nova.Wpf.App/Views/Dialogs/GlueAlertWindow.xaml.cs` |
| Class behind it | `GlueAlertWindow` in `Nova.Wpf.App/Views/Dialogs/GlueAlertWindow.xaml.cs` |
| Needs (constructor) | `IBadgePrompt` |
| Child views and controls | standard WPF controls only. Every named control: table [36.15](#3615-gluealertwindow). |
| Starts and refreshes | property bindings only |
| Code-behind events | `MuteButton_Click`, `CloseButton_Click` |
| Live PLC data | none directly |
| Messages it can show | none of its own |
| Layout | stacked panels |

### 10.42 AlarmPopup

**Purpose.** The alarm pop-up.

| Point | Detail |
|---|---|
| Open it | Opened by `AlarmPopupHost`. Access: Any; closing needs a badge |
| Files | `Nova.Hive/Dialogs/AlarmPopup.xaml`, `Nova.Hive/Dialogs/AlarmPopup.xaml.cs` |
| Class behind it | `AlarmPopup` in `Nova.Hive/Dialogs/AlarmPopup.xaml.cs` |
| Needs (constructor) | nothing from the container |
| Child views and controls | standard WPF controls only. Every named control: table [36.1](#361-alarmpopup). |
| Starts and refreshes | property bindings only |
| Code-behind events | `ChangeDetailBox_TextChanged`, `MuteButton_Click`, `ConfirmButton_Click`, `CloseButton_Click` |
| Live PLC data | `GVL_Alarm.fbAlarmManager.aAlarms` |
| Messages it can show | none of its own |
| Layout | first grid with rows Auto / Auto / Auto / Auto / Auto / Auto; first grid with columns Auto / * |

### 10.43 HiveStateDialog

**Purpose.** Choose Running, planned or manual downtime.

| Point | Detail |
|---|---|
| Open it | Click the HIVE chip. Access: Signed in |
| Files | `Nova.Hive/Dialogs/HiveStateDialog.xaml`, `Nova.Hive/Dialogs/HiveStateDialog.xaml.cs` |
| Class behind it | `HiveStateDialog` in `Nova.Hive/Dialogs/HiveStateDialog.xaml.cs` |
| Needs (constructor) | nothing from the container |
| Child views and controls | standard WPF controls only. Every named control: table [36.3](#363-hivestatedialog). |
| Starts and refreshes | property bindings only |
| Code-behind events | `Running_Click`, `PlannedDowntime_Click`, `ManualDowntime_Click`, `Cancel_Click` |
| Live PLC data | none directly |
| Messages it can show | none of its own |
| Layout | stacked panels |

### 10.44 PlannedDowntimeDialog

**Purpose.** The planned downtime reasons.

| Point | Detail |
|---|---|
| Open it | HiveStateDialog > Planned downtime. Access: Signed in |
| Files | `Nova.Hive/Dialogs/PlannedDowntimeDialog.xaml`, `Nova.Hive/Dialogs/PlannedDowntimeDialog.xaml.cs` |
| Class behind it | `PlannedDowntimeDialog` in `Nova.Hive/Dialogs/PlannedDowntimeDialog.xaml.cs` |
| Needs (constructor) | `IEnumerable` |
| Child views and controls | standard WPF controls only. Every named control: table [36.6](#366-planneddowntimedialog). |
| Starts and refreshes | property bindings only |
| Code-behind events | `Reason_Checked`, `DetailsBox_TextChanged`, `OkButton_Click`, `CancelButton_Click` |
| Live PLC data | none directly |
| Messages it can show | none of its own |
| Layout | stacked panels |

### 10.45 ManualDowntimeDialog

**Purpose.** Step-by-step choice of the downtime code.

| Point | Detail |
|---|---|
| Open it | HiveStateDialog > Manual downtime. Access: Signed in |
| Files | `Nova.Hive/Dialogs/ManualDowntimeDialog.xaml`, `Nova.Hive/Dialogs/ManualDowntimeDialog.xaml.cs` |
| Class behind it | `ManualDowntimeDialog` in `Nova.Hive/Dialogs/ManualDowntimeDialog.xaml.cs` |
| Needs (constructor) | `IManualDowntimeReasonProvider` |
| Child views and controls | standard WPF controls only. Every named control: table [36.4](#364-manualdowntimedialog). |
| Starts and refreshes | property bindings only |
| Code-behind events | `StepOptionList_SelectionChanged`, `IndexOrRepair_SelectionChanged`, `CategoryCombo_SelectionChanged`, `ReasonList_SelectionChanged`, `DetailsBox_TextChanged`, `BackButton_Click`, `OkButton_Click`, `CancelButton_Click` |
| Live PLC data | none directly |
| Messages it can show | none of its own |
| Layout | first grid with columns 125 / * |

### 10.46 OperatorDialog

**Purpose.** Card scan.

| Point | Detail |
|---|---|
| Open it | Opened when HIVE needs a badge. Access: Any |
| Files | `Nova.Hive/Dialogs/OperatorDialog.xaml`, `Nova.Hive/Dialogs/OperatorDialog.xaml.cs` |
| Class behind it | `OperatorDialog` in `Nova.Hive/Dialogs/OperatorDialog.xaml.cs` |
| Needs (constructor) | `IAccessControlService` |
| Child views and controls | standard WPF controls only. Every named control: table [36.5](#365-operatordialog). |
| Starts and refreshes | property bindings only |
| Code-behind events | `OperatorBox_PreviewTextInput`, `OperatorBox_PreviewKeyDown`, `OkButton_Click`, `CancelButton_Click` |
| Live PLC data | none directly |
| Messages it can show | none of its own |
| Layout | stacked panels |

### 10.47 ProcedureDialog

**Purpose.** Badge, old serial number, new serial number.

| Point | Detail |
|---|---|
| Open it | Opened by a planned downtime that records a part. Access: Signed in |
| Files | `Nova.Hive/Dialogs/ProcedureDialog.xaml`, `Nova.Hive/Dialogs/ProcedureDialog.xaml.cs` |
| Class behind it | `ProcedureDialog` in `Nova.Hive/Dialogs/ProcedureDialog.xaml.cs` |
| Needs (constructor) | `IAccessControlService`, `IList` |
| Child views and controls | standard WPF controls only. Every named control: table [36.7](#367-proceduredialog). |
| Starts and refreshes | property bindings only |
| Code-behind events | `OperatorBox_PreviewKeyDown`, `CheckButton_Click`, `OkButton_Click`, `CancelButton_Click` |
| Live PLC data | none directly |
| Messages it can show | none of its own |
| Layout | stacked panels |

### 10.48 ChoiceDialog

**Purpose.** Picks one option.

| Point | Detail |
|---|---|
| Open it | Opened when one value of a list is needed. Access: Signed in |
| Files | `Nova.Hive/Dialogs/ChoiceDialog.xaml`, `Nova.Hive/Dialogs/ChoiceDialog.xaml.cs` |
| Class behind it | `ChoiceDialog` in `Nova.Hive/Dialogs/ChoiceDialog.xaml.cs` |
| Needs (constructor) | `IEnumerable` |
| Child views and controls | standard WPF controls only. Every named control: table [36.2](#362-choicedialog). |
| Starts and refreshes | property bindings only |
| Code-behind events | `OkButton_Click`, `CancelButton_Click` |
| Live PLC data | none directly |
| Messages it can show | none of its own |
| Layout | stacked panels |

### 10.49 Layout of the Setting page

```text
+--------------------------------------------------------------------------------+
| Row 0:  [General][Manual][CNC][Access Control][Door Lock][Valve Model] ... [Log]|
+--------------------------------------------------------------------------------+
| Row 1:  one Border per tab, all in the same place.                             |
|         Visibility is bound to IsGeneralTab, IsManualTab, IsDoorLockTab, ...    |
+--------------------------------------------------------------------------------+
```

### 10.50 Layout of the Manual tab

```text
+--------------------------------------------------------------------------------+
| [Axis][IO Stepper][Cylinder][Vacuum][Scanner][CCD][SFC & PDCA][Robot]          |
| [Dispenser][Weighing][Vibration][Chiller][Laser]                               |
+-------------------------------------------+------------------------------------+
| device selector, buttons, inputs          | live status of the chosen device   |
+-------------------------------------------+------------------------------------+
```

---

## 11. Main Tab Implementation

A **main tab** is one of the page buttons in the bar (Home, Alarm, ...).

### 11.1 How the existing main tabs work

| Question | Answer |
|---|---|
| Where are they defined? | `AudioShellViewModel` constructor, `NavItems.Add(...)` |
| Which class draws them? | An `ItemsControl` over `NavItems` in `AudioShellView.xaml`, one `Button` each |
| How are they named? | `AppPageNames` value, plus the label text in `AudioNavItem` |
| Static or dynamic? | Fixed list, built once at start. The login only changes whether an item is permitted |
| What happens on a click? | `NavigateCommand` with the page name > `WpfNavigationService.NavigateTo` |
| How is the page loaded? | By the factory at first use, then kept |
| Who controls visibility? | All are visible. `IsPermitted` enables a login-gated one |
| Selection event? | `INavigationService.Navigated`; the page gets `OnNavigatedTo` / `OnNavigatedFrom` |
| Disposal? | None per page. Release PLC values in `OnNavigatedFrom` |

### 11.2 Add a main tab in 13 steps

Exercise 1 in section 33 gives the complete code. This is the map of the work. Example name: `Training`.

| Step | File | Exact place | Expected result |
|---|---|---|---|
| 1. Decide name, icon, access | - | - | "Training", glyph "Vision", no login |
| 2. Add the page name | `Nova.Abstractions\Data\AppPageNames.cs` | after `Settings,` | The enum has one more value |
| 3. Create the ViewModel | `Nova.ViewModels\Pages\Training\TrainingViewModel.cs` | new file | Class based on `AudioPageViewModel` |
| 4. Return the page name | same file | property `PageName` | `AppPageNames.Training` |
| 5. Create the view | `Nova.Wpf.App\Views\Pages\Training\TrainingView.xaml` and `.xaml.cs` | new files | A `UserControl` |
| 6. Map ViewModel to view | `Nova.Wpf.App\DataTemplates.xaml` | two `xmlns` lines and one `DataTemplate` before the `LoginViewModel` template | WPF knows how to draw the page |
| 7. Register the ViewModel | `App.xaml.cs`, `ConfigureServices` | after `services.AddSingleton<AudioSettingsViewModel>();` | The container can create it |
| 8. Add it to the factory | `App.xaml.cs` | after the `AppPageNames.Settings` case | Navigation finds it |
| 9. Add the button | `AudioShellViewModel.cs` | after the `Settings` item | A seventh icon |
| 10. Build | Visual Studio | Ctrl+Shift+B | Build succeeded |
| 11. Run and click | - | - | "Training page" is shown |
| 12. Test leaving and returning | - | - | The page keeps its state |
| 13. Test with and without login | - | - | As decided in step 1 |

**If a step is forgotten**

| Forgotten | What you see |
|---|---|
| Step 6 | The page shows the text `Nova.ViewModels.Pages.Training.TrainingViewModel` |
| Step 7 | An exception that no service for the type is registered |
| Step 8 | "Not a navigable page. Manual, MachineConfig, Recipe and Calibration are hosted inside Setting and Config rather than routed to." |
| Step 9 | No button |

### 11.3 Your own icon

Add three PNG files to `Nova.Wpf.UI\Assets\Icons\`: `Training_Energized.png`, `Training_De_energized.png` and `Training_Disabled.png`. The project includes `Assets\Icons\*.png` already. Then use `"Training"` as the glyph. A missing file gives an empty button, not an error.

---

## 12. Child Tab and Page Implementation

A **child tab** is a tab inside a page. This project has two patterns. Choose with this table:

| | Pattern A: names and panels | Pattern B: `TabItemViewModel` |
|---|---|---|
| Used in | Setting page, Data page | Manual, Recipe, Calibration, Machine Configs |
| Tab list | `ObservableCollection<string>` | `ObservableCollection<TabItemViewModel>` |
| Which panel is visible | One `Is...Tab` property per tab, bound to `Visibility` | WPF picks a `DataTemplate` by the ViewModel type |
| On and off screen | `OnShown()` / `OnHidden()` of `SettingsTabBase` | `Activate()` / `Deactivate()` of `IActivatableTab` |
| Access level | `Level`, `CanEdit`, `CanEditCritical` in the base class | Your own code |
| Places to edit | About ten | Two |
| Use it for | A new tab **on the Setting page** | Everything else |

### 12.1 Pattern B, existing example: the Manual tab

The list is static, built once in the constructor of `ManualViewModel`:

File: `Nova.ViewModels/Pages/Manual/ManualViewModel.cs`

```csharp
Tabs = new ObservableCollection<TabItemViewModel>
{
    new TabItemViewModel("Axis", "Move", new AxisControlViewModel(axisService, axisMonitor, dialogService, settingsService), "Manual.Axis"),
    new TabItemViewModel("IO Stepper", "Activity", new StepperControlViewModel(stepperService, axisMonitor, dialogService), "Manual.Stepper"),
    new TabItemViewModel("Cylinder", "CircleDot", new CylinderControlViewModel(cylinderService, digitalIO), "Manual.Cylinder"),
    new TabItemViewModel("Vacuum", "Wind", new VacuumControlViewModel(vacuumService, digitalIO), "Manual.Vacuum"),
```

The view maps each type:

File: `Nova.Wpf.App/Views/Pages/Manual/ManualView.xaml`

```xml
<TabControl ItemsSource="{Binding Tabs}"
            SelectedItem="{Binding SelectedTab}">
    <TabControl.Resources>
        <!-- Content templates: only Axis is built out -->
        <DataTemplate DataType="{x:Type manualVm:AxisControlViewModel}">
            <local:AxisControlView/>
        </DataTemplate>

        <DataTemplate DataType="{x:Type manualVm:StepperControlViewModel}">
            <local:StepperControlView/>
        </DataTemplate>
```

`TabItemViewModel(title, icon, viewModel, key)`: the icon is a Lucide icon name. `ManualViewModel` calls `Deactivate()` on the old tab and `Activate()` on the new one when the selection changes, and does the same when the page is left or shown.

**Add a tab here:** (1) create the ViewModel with `IActivatableTab`; (2) create the view; (3) add one `TabItemViewModel` to the list; (4) add one `DataTemplate` to `TabControl.Resources`. If step 4 is forgotten, the tab shows the class name as text.

Exercise 2 builds a page with two child tabs in this pattern, complete.

### 12.2 Pattern A, existing example: the Setting page

The base class of every tab:

File: `Nova.ViewModels/Pages/Setting/Tabs/SettingsTabBase.cs`

```csharp
public abstract class SettingsTabBase : ObservableObject
{
    private readonly SynchronizationContext _ui = SynchronizationContext.Current;
    private AccessLevel _level;

    /// <summary>The tab's name on the segmented control.</summary>
    public abstract string Title { get; }

    public AccessLevel Level
    {
        get { return _level; }
        set
        {
            if (!SetProperty(ref _level, value))
                return;

            OnPropertyChanged(nameof(IsLoggedIn));
            OnPropertyChanged(nameof(CanEdit));
            OnPropertyChanged(nameof(CanEditCritical));
            OnLevelChanged();
        }
    }

    public bool IsLoggedIn => Level != AccessLevel.None;

    /// <summary>Level 2 or 3.</summary>
    public bool CanEdit => Level >= AccessLevel.Level2;

    /// <summary>Level 3: "Admin ID is logged. Can change all parameters" (slide 39).</summary>
    public bool CanEditCritical => Level >= AccessLevel.Level3;

    /// <summary>Called when the operator's level changed.</summary>
    protected virtual void OnLevelChanged()
    {
    }

    /// <summary>Called when the tab is brought on screen; re-read what it shows.</summary>
    public virtual void OnShown()
    {
    }

    /// <summary>Called when the tab leaves the screen; drop unsaved edits.</summary>
    public virtual void OnHidden()
    {
    }

    /// <summary>
    /// Runs on the UI thread - for events a service raises on its own thread. Always
    /// posted: WPF may give the UI thread a different context instance, so comparing
    /// contexts cannot tell whether this already is the UI thread.
    /// </summary>
    protected void OnUi(Action action)
    {
        if (_ui == null)
            action();
        else
            _ui.Post(_ => action(), null);
    }
}
```

A new Setting tab needs all of these places in `Nova.ViewModels\Pages\Setting\AudioSettingsViewModel.cs`. Exercise 15 shows each one as code.

| Place | What to add |
|---|---|
| Attribute of `_selectedTab` | `nameof(IsLineCounterTab)` |
| `Is...Tab` properties | one property |
| Tab properties | `public LineCounterTabViewModel LineCounter { get; }` |
| `OnNavigatedTo` | `OnShown()` when the tab is the selected one |
| `TabFor` | title to object |
| `ApplyLevelToTabs` | pass the access level |
| `BuildTabs` | when the tab is offered, and where it stands |
| Constructor parameter | the service, optional, at the end |
| Constructor body | create the tab |
| `AudioSettingsView.xaml` | one `Border` with `Grid.Row="1"` and the `Visibility` binding |

`BuildTabs` runs again when the access level changes, so the Setting tabs are dynamic. Manual and CNC refuse to open or close while the machine homes, and CNC also while the auto sequence runs.

### 12.3 Several pages, switching, data and state

| Task | How in this project | Example |
|---|---|---|
| Several pages inside one tab | Pattern B again, inside the child ViewModel (`ITabHost`) | `SettingsGroupViewModel` |
| Switch by code | Set `SelectedTab = Tabs[1]` | `ManualViewModel` |
| Pass data to a child page | Constructor argument, or a property set before showing it | `new AxisControlViewModel(axisService, ...)` |
| Share a service | Pass the same interface to both ViewModels. It is one object | `IAxisMonitorService` in the Axis and Stepper tabs |
| Keep state | Nothing to do: the ViewModel is kept. The view may be drawn again, so never keep state in the view | all pages |
| Load and unload | `Activate` / `Deactivate`, `OnShown` / `OnHidden`, `OnNavigatedTo` / `OnNavigatedFrom`. Do not use the WPF `Loaded` event for PLC work | `AxisControlViewModel` |
| Unsaved edits on leaving | Implement `IEditableTab` (`IsEditing`, `CancelEdit`) | `GantryRecipeViewModel` |

---

## 13. UI Controls and Button Implementation

### 13.1 Rules

1. A control gets its value from a binding. `x:Name` is needed only when code-behind uses the control.
2. Use the `Audio.*` styles so that all screens look the same.
3. Put colours into styles, never into C#.
4. Texts of the shipped product go through translation (13.4).

### 13.2 Each control in the style of this project

| Control | XAML | ViewModel property |
|---|---|---|
| Main button | `<Button Style="{StaticResource Audio.FilledButton}" Content="Start" Command="{Binding StartCommand}"/>` | `IAsyncRelayCommand StartCommand` |
| Second button | `Style="{StaticResource Audio.Button}"` | `IRelayCommand` |
| Label | `<TextBlock Style="{StaticResource Audio.Body}" Text="{Binding CountText}"/>` | `string` |
| Text box | `<TextBox Style="{StaticResource Audio.TextBox}" Text="{Binding SetPointText, UpdateSourceTrigger=PropertyChanged}"/>` | `string` |
| Numeric input | The same text box; parse and check in the ViewModel (`double.TryParse`, range) | `string` |
| Dropdown | `<ComboBox Style="{StaticResource Audio.ComboBox}" ItemsSource="{Binding Modes}" SelectedItem="{Binding SelectedMode}" DisplayMemberPath="Name"/>` | list and selected item |
| Check box | `<CheckBox Content="Enable" IsChecked="{Binding IsEnabled}"/>` | `bool` |
| Indicator | An `Ellipse` with a `DataTrigger` (exercise 10), or `StatusIndicator` with `IsActive` | `bool` |
| Table | `<DataGrid Style="{StaticResource Audio.DataGrid}" ItemsSource="{Binding Rows}"/>` | `ObservableCollection<T>` |
| Progress bar | `<ProgressBar Minimum="0" Maximum="100" Value="{Binding Percent, Mode=OneWay}" Height="8"/>` | `double` |
| Alarm indicator | A `TextBlock` with a `DataTrigger` that turns it red, as the Log tab's title does | `bool HasAlert` |
| PLC value | A label bound to a property that `Refresh()` fills from a subscription (exercise 9) | `string` |
| Card around a group | `<Border Style="{StaticResource Audio.Card}">` | - |

**Text styles:** `Audio.LargeTitle`, `Audio.Title1` to `Title3`, `Audio.Headline`, `Audio.Body`, `Audio.Callout`, `Audio.Subheadline`, `Audio.Footnote`, `Audio.Caption1`, `Audio.FieldLabel`, `Audio.EmptyState`.

### 13.3 The code behind a control

`[ObservableProperty]` writes the property for you. From

```csharp
[ObservableProperty]
private string _countText = "-";
```

the toolkit creates `public string CountText { get; set; }`, which tells the screen about each change. The class must be `partial` and derive from `ObservableObject`. To react to a change, write `partial void OnCountTextChanged(string value)`.

### 13.4 Translated texts

```xml
<TextBlock Text="{loc:Tr Txt_StartResumeTheMachine}"/>
```

1. Add the key and the English text to `Nova.Wpf.App\Localization\Strings.resx`.
2. Add the same key to `Strings.vi.resx` and `Strings.zh-CN.resx`.
3. Use only letters, digits and `_` in the key.
4. In the view add `xmlns:loc="clr-namespace:Nova.Wpf.UI.Localization;assembly=Nova.Wpf.UI"`.

`{loc:TrBinding Path}` translates a text that comes from a property. The exercises use plain English text to stay short.

### 13.5 Every existing button

Section 36 lists every button with its command, its method, the backend call and the PLC variable: 549 table rows for 47 views.

### 13.6 Add a button

| Step | Where | Do |
|---|---|---|
| 1 | View | Add the `Button` with style, text and `Command` binding |
| 2 | ViewModel | Declare `public IAsyncRelayCommand StartCommand { get; }` |
| 3 | ViewModel constructor | `StartCommand = new AsyncRelayCommand(StartAsync, () => CanStart);` |
| 4 | ViewModel | Write `StartAsync`: check, ask, call the service, show the result, catch errors |
| 5 | Interface | Add the method to the service interface |
| 6 | Service | Implement it |
| 7 | Symbol map | Add the PLC name if there is a new one |
| 8 | Test | Success, "No" in the question, PLC away, double click |

The complete handler from exercise 4 (new code):

```csharp
private async Task StartAsync()
{
    if (!_dialog.Confirm("Send the start request to the PLC?", "Training"))   // 1. ask
        return;

    try
    {
        await _training.StartAsync();                                          // 2. backend, not on the UI thread
        Message = "Start request sent at " + DateTime.Now.ToString("HH:mm:ss") + ".";   // 3. success
    }
    catch (Exception ex)
    {
        Message = "Start request failed.";                                     // 4. failure on the page
        _dialog.ShowError("The start request could not be sent: " + ex.Message, "Training");  // and in a window
    }
}
```

`AsyncRelayCommand` keeps the button disabled while the method runs, so a double click does not send twice.

---

## 14. Event Handler Implementation

### 14.1 Command or event?

| Case | Use | Existing example |
|---|---|---|
| A click | `Command` | almost every button |
| Press **and** release matter (jog) | Mouse events in code-behind that call the ViewModel | `AxisControlView.xaml.cs`, `CncTabView.xaml.cs`, `GantryRecipeView.xaml.cs`, `CNCRecipeView.xaml.cs` |
| A pop-up window without a ViewModel | `Click` handlers in the window's code | `Nova.Hive\Dialogs\*.xaml.cs` |
| The value of a control changed | `partial void On...Changed` in the ViewModel | `OnSelectedAxisChanged` |
| Window closing | `Window_Closing` in `MainWindow.xaml.cs` | one place |

Why jog needs events: a `Command` fires once at the end of a click. A jog must start on *press* and stop on *release*. Existing code for the CNC tab:

File: `Nova.Wpf.App/Views/Pages/Audio/CncTabView.xaml.cs`

```csharp
private void JogPlus_PreviewMouseDown(object sender, MouseButtonEventArgs e)
{
    if (e.ChangedButton == MouseButton.Left && Channel != null)
        _ = Channel.JogPressAsync(true);
}
```

The release handler is also attached to `MouseLeave` and `LostMouseCapture`. *Why:* if the pointer leaves the button, the axis must still stop.

### 14.2 How a handler is registered

```text
XAML:         Command="{Binding StartCommand}"      looks for a property StartCommand in the DataContext
Constructor:  StartCommand = new AsyncRelayCommand(StartAsync, () => CanStart);
or:           [RelayCommand] private async Task Start() { ... }     creates StartCommand for you
```

Both forms are used in this project. With `[RelayCommand]` the class must be `partial`, and the method name plus `Command` is the property name.

### 14.3 Enable and disable

`CanStart` is only asked again when you say so:

```csharp
partial void OnIsLiveChanged(bool value)
{
    StartCommand.NotifyCanExecuteChanged();
}
```

Forgetting this line is the most common reason for a button that stays grey.

---

## 15. Backend Architecture

### 15.1 Services

*Backend* here means the classes in `Nova.Wpf.App\Services`, plus `Nova.Alarm`, `Nova.Hive` and `Master.*`.

| Folder in `Nova.Wpf.App\Services` | Job |
|---|---|
| `Twincat\Connection` | The one ADS connection, status sources, `PlcValues` (type conversion) |
| `Twincat\Devices` | Adapters over servos, steppers, cylinders, vacuums, CNC |
| `Twincat\HmiDisplay` | C# copies of PLC structs |
| `Twincat\Machine` | Start / Pause / Stop, machine mode, homing, heartbeat |
| `Twincat\Mapping` | The symbol map and its check |
| `Twincat\Recipes`, `IO`, `Data`, `Unit`, `Logging`, `Calibration` | Recipes, digital IO, values, finished units, PLC logs, 5-axis motion |
| `Devices` | Device lists for the Manual tabs |
| `Hive`, `Rms`, `Comm` | Checks against HIVE, RMS and MES |
| `Stores` | Files: recipes, settings, consumables, CSV export |
| `Access` | Badge, session, automatic logout |
| `Ui` | Dialogs, file dialogs, navigation |
| `Localization`, `Logging` | Language, running log, health recorder |

Section 34.2 lists the constructor, methods, properties and users of 200 classes.

### 15.2 Lifetimes

Everything is a singleton. That has two effects:

- A service or page keeps its state for the whole run.
- An event subscription lives as long as the application, unless you remove it. That is why the live values are taken in `Activate` and released in `Deactivate`.

The container disposes objects that **it** created (`AddSingleton<IService, Service>()` or a factory). An object that you pass ready-made (`AddSingleton(new X())`) is not disposed.

### 15.3 What belongs where

| Belongs in the ViewModel | Belongs in the service |
|---|---|
| Texts, colours as states, enabled or not | PLC names, ADS calls, conversion |
| Asking the user | Pulses, timing, read-back |
| Checking what was typed | Checking that the PLC is there |
| Choosing what to show | Files, database, HTTP |
| - | **Not here either:** machine sequences and interlocks. They belong in the PLC |

### 15.4 Add a backend method

1. **Interface.** `Nova.Abstractions\Services\Plc\ITrainingService.cs`: `Task StartAsync();`
2. **Service.** `Nova.Wpf.App\Services\Twincat\Training\TwincatTrainingService.cs`: implement it, inside `Task.Run`.
3. **Register.** `App.xaml.cs`: `services.AddSingleton<ITrainingService>(sp => new TwincatTrainingService(plc, subscriptions, plcMap.Training));`
4. **Use.** Take `ITrainingService` in the ViewModel's constructor.
5. **Call.** `await _training.StartAsync();` in `try` / `catch`.

| To add... | Do | Pattern to copy |
|---|---|---|
| A new service | Interface, class, registration (above) | `IHomingService` / `TwincatHomingService` |
| A model | A plain class with properties in `Nova.Abstractions\Data\Models` or beside the interface | `TrainingStatus` of exercise 8 |
| Data processing | A `static` method without PLC or UI, so that it can be tested alone | `StatusDataCalculator` |
| A complete flow | View > ViewModel > interface > service > PLC and back | exercises 1 to 14 |

### 15.5 How exceptions travel

```mermaid
flowchart LR
  PLC[ADS error] --> C[TwincatPlcConnection throws]
  C --> S[Service: lets it through, or adds a reason]
  S --> VM[ViewModel: catch]
  VM --> D[ShowError]
  VM --> M[Text on the page]
  X[Not caught anywhere] --> G[App: Crash.log, message, RunShutdown]
```

An exception that nobody catches on the UI thread **closes the application**. Every command that calls a service therefore needs `try` / `catch`.

---

## 16. Backend-to-UI Communication

### 16.1 The way back

```text
PLC value changes
  -> PlcSubscriptions.ValueChanged   (ADS thread)
  -> service: is it one of mine?  -> Changed event
  -> ViewModel: _ui.Post(Refresh)    (moves to the UI thread)
  -> ViewModel property changes -> PropertyChanged -> WPF redraws the control
```

### 16.2 Three ways to reach the UI thread

| Way | Where | Example |
|---|---|---|
| `SynchronizationContext.Current` stored at creation, then `Post` | ViewModels (no WPF allowed) | `SettingsTabBase.OnUi`, exercise 8 |
| `Application.Current.Dispatcher.BeginInvoke` | Classes in `Nova.Wpf.App`. A view uses its own `Dispatcher` | `StaticDynamicView.PlcValueChanged` |
| `await` | Inside a command, the code after `await` is on the UI thread again | every `AsyncRelayCommand` method |

File: `Nova.Wpf.App/Calibrations/StaticDynamic/StaticDynamicView.xaml.cs`

```csharp
private void PlcValueChanged(object sender, string symbol)
{
    if (symbol != null && (symbol.StartsWith("GVL_StaticDynamic.", StringComparison.OrdinalIgnoreCase)
        || string.Equals(symbol, PlcRunMode, StringComparison.OrdinalIgnoreCase)))
        Dispatcher.BeginInvoke(new Action(ShowStatus));
}
```

Wrong thread, typical error: `InvalidOperationException: The calling thread cannot access this object because a different thread owns it`, or an error that a collection view does not support changes from a different thread.

### 16.3 Messages to the user

`IDialogService` (implemented by `WpfDialogService`):

| Method | Use | Thread |
|---|---|---|
| `ShowInfo`, `ShowCaution`, `ShowWarning`, `ShowError` | Tell something. Returns at once | Any |
| `Confirm` | Yes or no. Waits for the answer | Any; the window itself opens on the UI thread |

---

## 17. TwinCAT Communication Architecture

### 17.1 The terms

| Term | Meaning |
|---|---|
| *TwinCAT* | Beckhoff's software that turns a PC into a PLC |
| *ADS* | The protocol to read and write PLC variables from another program |
| *ADS router* | The Windows service that carries ADS messages. TwinCAT installs it |
| *AMS Net ID* | The address of a TwinCAT system, six numbers, for example `127.0.0.1.1.1` for this PC |
| *Port* | Which program in that system. `851` is the first TwinCAT 3 PLC |
| *Route* | The entry in the router that tells it how to reach another AMS Net ID |
| *Symbol* | The full variable name: program or global list, dot, variable |
| *Handle* | A number that the PLC gives for a symbol. Reading by handle is faster and needed for raw bytes |
| *Notification* | A message that the PLC sends by itself when a value changes |

### 17.2 The classes

```mermaid
flowchart TD
  J1[CardsConfiguration.json] --> MC[MachineConfiguration]
  MC --> CARD[TwincatCard<br/>holds the AdsClient]
  CARD --> CONN[TwincatPlcConnection<br/>one connection, one lock]
  CONN --> SUBS[PlcSubscriptions<br/>all live values]
  CARD --> LIB[Library devices: AxisServo, IOStepper,<br/>Cylinder, Vacuum, Vision, Scanner]
  J2[PlcSymbols.json] --> MAP[PlcSymbolMap]
  MAP --> SVC
  CONN --> SVC[Services in Services/Twincat]
  SUBS --> SVC
  LIB --> AD[Adapters in Twincat/Devices]
  SUBS --> AD
  SVC --> VM[ViewModels, through interfaces]
  AD --> VM
```

| Class | File | Responsibility |
|---|---|---|
| `TwincatCard` | `Teal.Library.Twincat\TwincatCard.cs` | Owns the `AdsClient`. `ConnectCard`, `Read`, `Write`, digital IO arrays |
| `TwincatPlcConnection` | `Nova.Wpf.App\Services\Twincat\Connection` | The door for all other code. Every call takes the lock `SyncRoot`, because one client is shared by many threads |
| `PlcSubscriptions` | `Nova.Alarm` | Notifications, reconnect, held values |
| `PlcSymbolMap` | `Services\Twincat\Mapping` | Names |
| `PlcSymbolCheck` | same folder | Looks every name up once after the connection and reports the missing ones |

**There is one connection.** Never create a second `AdsClient`.

### 17.3 Two ways to a device

- **Library devices** (servo, stepper, cylinder, vacuum, camera, scanner): the library builds the symbol from the card's block name and the device's `Id`. Example: servo 1 is `MAIN.servocall.servoItf[1].HMI_CMD` for commands and `MAIN.servocall.servo[1].HMI_DISPLAY` for status.
- **Everything else**: a name in `PlcSymbols.json`.

---

## 18. TwinCAT Connection Configuration

### 18.1 The settings

File in the data folder: `CardsConfiguration.json` (shipped copy: `Nova.Wpf.App\Data\CardsConfiguration.json`).

File: `Nova.Wpf.App/Data/CardsConfiguration.json`

```json
{
  "ConnectionId": "10.138.34.84.1.1",
  "PortNo": 851,
  "DBName": "MAIN",
  "StepperDUTName": "steppercall",
  "ServoDUTName": "servocall",
  "CylinderDUTName": "cylindercall",
  "VacuumDUTName": "vaccumcall",
  "InputCount": 225,
  "OutputCount": 188,
  "InputArray": "GVL_Inputs.Inputs",
  "OutputArray": "GVL_Outputs.Outputs",
  "IOFirstIndex": 1,
  "VisionDUTName": "visioncall",
  "ScannerDUTName": "scannercall"
}
```

| Entry | Meaning |
|---|---|
| `ConnectionId` | AMS Net ID of the PLC. Change it per machine |
| `PortNo` | Port of the PLC runtime |
| `DBName` + `...DUTName` | The PLC block of each kind of device, for example `MAIN.servocall` |
| `InputArray`, `OutputArray`, `InputCount`, `OutputCount`, `IOFirstIndex` | The digital IO arrays |

### 18.2 How the connection starts

1. `MachineConfiguration.Load(dataDirectory)` reads the file. If no card is usable, the start ends with "There is no usable PLC card in Data\CardsConfiguration.json ...".
2. `TwincatPlcConnection` is created with this card.
3. `PlcSubscriptions.Start()` runs after the window is visible. It asks `IsConnected`, which connects.
4. `IsConnected` is true only when the ADS client is connected **and** the PLC is in Run.

File: `Nova.Wpf.App/Services/Twincat/Connection/TwincatPlcConnection.cs`

```csharp
public bool IsConnected
{
    get
    {
        lock (SyncRoot)
        {
            if (!Card.Client.IsConnected && DateTime.UtcNow >= _nextConnectAttemptUtc)
            {
                _nextConnectAttemptUtc = DateTime.UtcNow + ReconnectInterval;
                Card.ConnectCard();
            }

            return Card.IsConnected;
        }
    }
}
```

### 18.3 Check a connection by hand

1. TwinCAT icon in the Windows tray: the target must be in **Run** (green).
2. On the target: TwinCAT XAE > SYSTEM > Routes shows its AMS Net ID.
3. The HMI PC needs a route to the target, and the target one back. Add it in the TwinCAT router's *Edit Routes*.
4. Compare the ID with `ConnectionId`, digit by digit.
5. The firewall must allow ADS. **General guidance:** TCP port 48898; UDP 48899 for the route search.
6. In the application: Home shows the PLC connection, and the Error log says "ADS connect to ... failed: ..." with the reason.

### 18.4 Loss and return

```mermaid
stateDiagram-v2
  [*] --> NotLive: Start
  NotLive --> Live: connected, PLC in Run, everything subscribed
  Live --> NotLive: PLC stops, cable, download (LiveChanged)
  NotLive --> NotLive: try again every 5 s
  Live --> [*]: Stop
  NotLive --> [*]: Stop
```

You do not write reconnect code. When `IsLive` becomes true again, all wanted values are subscribed again and `ValueChanged` / `LiveChanged` arrive. Your screen must only show "not live" correctly (exercise 14).

---

## 19. PLC Variable Mapping

### 19.1 Where names live

```text
Data\PlcSymbols.json            "Commands": { "Start": "MAIN.bStartPb", ... }
        |  read once at start by PlcSymbolMap.Load
        v
PlcSymbolMap.Commands.Start     (a string property)
        |  passed to the service in App.xaml.cs
        v
TwincatMachineOrchestrator      writes to that symbol
```

- Names are **symbolic**. Handles are used only inside `ReadBytes` / `WriteBytes`, for one call.
- A blank entry means "the PLC does not have it yet". The function reports itself as not available.
- `Data\PlcSymbols.json` in the project is only the **shipped default**. The application reads the copy in the data folder (`C:\TEAL\Data` by default) and never overwrites a file there.

> **Most frequent trap.** You add a variable to the file in the project, start, and it is "blank". Reason: the data folder still has the older file. **Edit both files**, and tell the person who updates the machine to do the same.

### 19.2 Add a variable in 10 steps

| Step | Do | Check |
|---|---|---|
| 1 | Agree name, type, direction and meaning with the PLC developer | Written down |
| 2 | Search `PlcSymbols.json` for the name. It may already be mapped | Ctrl+F: no result |
| 3 | The PLC developer adds the variable, builds, activates | Visible online in XAE |
| 4 | Add the entry to `Nova.Wpf.App\Data\PlcSymbols.json`, with the type in a comment | JSON comma correct |
| 5 | Add the same entry to the file in your data folder | Same text |
| 6 | Add a property to the section class in `PlcSymbolMap.cs`. For a new section also: the property in `PlcSymbolMap`, a line in `Normalised()` | It compiles |
| 7 | Add it to `NamedSymbols()` | The start check covers it |
| 8 | Pass the section to your service in `App.xaml.cs` | |
| 9 | Read, write or follow it in the service, with the C# type of table 19.4 | |
| 10 | Start with the PLC. The warning "PLC variable(s) named in Data\PlcSymbols.json do not exist in the PLC" must not name it | Value correct in both directions |

Real example of a section class: `TrainingSymbols` in exercise 5. Real example of the reader's handling of blank names:

File: `Nova.Wpf.App/Services/Twincat/Mapping/PlcSymbolMap.cs`

```csharp
public static bool Has(string symbol)
{
    return !string.IsNullOrWhiteSpace(symbol);
}

/// <summary>The entry trimmed, or empty when it is blank.</summary>
public static string Of(string symbol)
{
    return string.IsNullOrWhiteSpace(symbol) ? string.Empty : symbol.Trim();
}
}

```

### 19.3 Avoid duplicates

- One variable, one entry. If two screens need the value, both use the same service.
- `PlcSubscriptions` counts the followers of a symbol. Two screens that follow the same symbol cause one notification, not two.
- Do not read a member of a struct separately when the whole struct is followed already.

### 19.4 Types

| PLC type | Size (bytes) | C# type to follow or write | Note |
|---|---|---|---|
| BOOL | 1 | `bool` | In a struct: `[MarshalAs(UnmanagedType.I1)]` |
| BYTE, USINT | 1 | `byte` | General guidance |
| INT | 2 | `short` | **Not** `int` |
| UINT, WORD | 2 | `ushort` | |
| DINT | 4 | `int` | |
| UDINT, DWORD | 4 | `uint` | |
| REAL | 4 | `float` | Write `(float)value` |
| LREAL | 8 | `double` | |
| TIME | 4 | `uint` (milliseconds) | A read may return `TimeSpan`; `PlcValues.Number` handles it |
| STRING(n) | n + 1 | Read on demand with `ReadSymbol`. In a struct: `ByValTStr` with `SizeConst = n + 1` | `PlcSubscriptions` cannot follow a plain `string` |
| ENUM | 2 by default | `short`, then cast to a C# enum | Example: the PLC enum `E_MachineState` is followed as `short` and cast to `PlcMachineState` |
| STRUCT | sum with padding | A C# struct with the same fields in the same order | Size is checked before subscribing |
| ARRAY | n x element | Follow the elements one by one, or a struct that contains the array | Elements: `GVL_X.aValues[1]`. The index starts where the PLC declares it |

> **A wrong type can fail silently.** `PlcSubscriptions.Get<int>()` for a value that is held as `short` returns the fallback (0), without an error. Use the same C# type in `Follow` and in `Get`.

A struct mirror, existing code:

File: `Nova.Wpf.App/Services/Twincat/HmiDisplay/VACUUM_SD_HMI_DISPLAY.cs`

```csharp
[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct VACUUM_SD_HMI_DISPLAY : IVacuumHmiDisplay
{
    /// <summary>The vacuum sensor sees vacuum.</summary>
    [MarshalAs(UnmanagedType.I1)] public bool bVACUUM_OK;

    /// <summary>The vacuum valve is on.</summary>
    [MarshalAs(UnmanagedType.I1)] public bool bVACUUM_ON;

    /// <summary>The blow valve is on.</summary>
    [MarshalAs(UnmanagedType.I1)] public bool bBLOW_ON;
```

`Pack = 8` gives TwinCAT's normal alignment. A PLC struct declared with `pack_mode := '1'` has no padding and needs `Pack = 1`.

### 19.5 When a name does not work

1. Copy the symbol from the JSON file into the watch window of XAE. Does it exist?
2. Is it the file in the **data folder** that you changed?
3. Is the array index inside the range?
4. Does the variable hide behind a property, a reference or `VAR_TEMP`? ADS cannot reach those by name.
5. After a PLC change, was the configuration activated on the target that `ConnectionId` names?

---

## 20. TwinCAT Read Operations

| | Read once | Read a known struct as bytes | Follow |
|---|---|---|---|
| Method | `ReadSymbol(name)` | `ReadBytes(name, size)` | `PlcSubscriptions.Follow` |
| Use for | A value on a button press, a string, a check after writing | Large tables | Everything that is on screen |
| Thread | Worker thread | Worker thread | - |
| Load | One network trip each time | One | Only on a change |

File: `Nova.Wpf.App/Services/Twincat/Connection/TwincatPlcConnection.cs`

```csharp
public object ReadSymbol(string symbolPath)
{
    lock (SyncRoot)
    {
        return Card.Client.ReadValue(symbolPath);
    }
}
```

- `ReadSymbol` returns `object`. Convert it: `Convert.ToDouble(...)`, `(bool)...`. `PlcValues.Number`, `Flag` and `Text` do this safely, also for blank names.
- It **throws** when the symbol is missing or the PLC is away.
- It blocks. On the UI thread the window would freeze until the ADS timeout.

Complete read, from exercise 6 (new code):

```csharp
public Task<double> ReadTemperatureAsync()
{
    return Task.Run(() =>                                       // worker thread
        Convert.ToDouble(_plc.ReadSymbol(                       // REAL arrives as float
            Require(_names.Temperature, "Temperature"))));      // blank or not connected: clear error
}
```

**Never poll.** Do not read in a timer. The one exception in this project, by decision, is the digital IO (and the robot IO): it is read every 200 ms, only while its screen is visible.

---

## 21. TwinCAT Write Operations

File: `Nova.Wpf.App/Services/Twincat/Connection/TwincatPlcConnection.cs`

```csharp
public void WriteSymbol(string symbolPath, object value)
{
    lock (SyncRoot)
    {
        Card.Client.WriteValue(symbolPath, value);
    }
}
```

### 21.1 Four kinds of writing

| Kind | How | Existing example |
|---|---|---|
| **Pulse** | TRUE, wait 200 ms, FALSE | Start, Pause, Stop, Reset; calibration start |
| **Level** | TRUE while something is held, FALSE after | `ManualMode`, jog keys, stepper enable |
| **Value** | One write, then read back | Stepper velocity, exercise 7 |
| **Table** | Clear "loaded", write everything, read back, compare, set "loaded" | Recipes in `TwincatRecipeService` |

The pulse, existing code:

File: `Nova.Wpf.App/Calibrations/StaticDynamic/StaticDynamicView.xaml.cs`

```csharp
private static void Pulse(string symbol)
{
    App.Plc.WriteSymbol(symbol, true);
    try
    {
        Thread.Sleep(PulseMilliseconds);
    }
    finally
    {
        App.Plc.WriteSymbol(symbol, false);
    }
}
```

*Why `finally`:* if the wait is interrupted, the bit still goes back to FALSE. *Why 200 ms:* the PLC sees the rising edge in several cycles.

### 21.2 Rules

1. Convert to the exact PLC type: `(short)`, `(float)`. A wrong size gives an ADS error.
2. Check the range **before** you write. Also refuse `NaN`: write the test as `!(value >= min && value <= max)`.
3. Write on a worker thread.
4. After a write that matters, read back and show what the PLC holds.
5. A level that can move something must also be cleared on: release, pointer leaves, tab left, application closed.
6. The PLC decides whether a command is allowed. The HMI may check first for a better message, but it is not the safety layer.
7. Log commands of an operator: `Logger.WriteLog(LogType.Info, ...)`, or `IAccessLog` for protected actions.

---

## 22. Subscription Architecture

### 22.1 Four words that are often mixed up

| Word | Meaning here |
|---|---|
| *Read* | I ask once, the PLC answers once |
| *Write* | I send a value |
| *Notification* | The ADS message that the PLC sends when a value changed |
| *Subscription* | My standing order for notifications: `Follow` or `Watch` |

### 22.2 `PlcSubscriptions`

| Member | Meaning |
|---|---|
| `Watch(symbol, type)` | Follow for the whole run. For values that are needed on every page, such as the machine state |
| `Watch(symbol, type, checkEvery)` | The same with its own check interval |
| `Follow(list)` | Follow now. Returns an `IDisposable`; dispose it to stop. For everything on a screen |
| `TryGet<T>`, `Get<T>(symbol, fallback)` | The last value received. No network trip |
| `IsLive`, `NotLiveReason` | Are the values current, and if not, why |
| `IsMissing(symbol)` | The PLC does not have it, or the struct size is wrong |
| `ValueChanged` | Event with the symbol name, **on the ADS thread** |
| `LiveChanged` | Event when `IsLive` changes |
| `Start()`, `Stop()` | Called by `App` only |

File: `Nova.Alarm/PlcSubscriptions.cs`

```csharp
public IDisposable Follow(IEnumerable<KeyValuePair<string, Type>> symbols)
{
    List<KeyValuePair<string, Type>> followed = (symbols ?? Enumerable.Empty<KeyValuePair<string, Type>>())
        .Where(s => !string.IsNullOrWhiteSpace(s.Key))
        .ToList();

    Add(followed, OnChange);
    return new Following(this, followed);
}
```

### 22.3 What happens inside

```mermaid
sequenceDiagram
  participant S as Screen service
  participant P as PlcSubscriptions
  participant A as PLC
  S->>P: Follow(symbols)
  P->>P: count per symbol + 1
  P->>A: AddDeviceNotificationEx (new symbols only, on a pool thread)
  A-->>P: first value at once
  P-->>S: ValueChanged(symbol)
  A-->>P: value on every change (checked every 100 ms)
  P-->>S: ValueChanged(symbol)
  S->>P: Dispose()
  P->>P: count per symbol - 1
  P->>A: delete the notification when the count is 0
```

- **Frequency:** the PLC checks every 100 ms and sends only a change. The sequence log uses 10 ms, because its entries are short-lived.
- **Struct:** compared by size first. Text in the Error log when it differs: "... is 24 bytes but X is 20 (the PLC struct and X must declare the same fields in the same order)".
- **Missing symbol:** logged once, tried again after the next connection.
- **PLC restart or download:** all notifications are dropped and made again.

---

## 23. Subscription Creation and Management

### 23.1 Create one

1. Map the name (section 19).
2. In the service, list name and type.
3. `Follow()` returns `_subscriptions.Follow(list)`.
4. In the service constructor, attach to `ValueChanged` and `LiveChanged`. In the handler, check whether the symbol is yours, then raise your own `Changed` event. Nothing else.
5. `Read()` builds a status object from `Get<T>`.
6. In the ViewModel, `Activate`: attach to `Changed`, call `Follow()`, call `Refresh()` once.
7. In `Deactivate`: detach, `Dispose()`, set the field to `null`.
8. `Refresh()` runs on the UI thread and copies the status into properties.

Complete code: exercises 8 and 9.

### 23.2 By kind of value

| Value | Type in `Follow` | Read it with | Existing example |
|---|---|---|---|
| BOOL | `typeof(bool)` | `Get<bool>(symbol)` | `TwincatHomingService` (`bHomed`) |
| Number (DINT) | `typeof(int)` | `Get<int>(symbol)` | exercise 8 |
| Number (REAL / LREAL) | `typeof(float)` / `typeof(double)` | `Get<float>` / `Get<double>` | `TwincatDispenserDataService` (regression values) |
| Machine state | `typeof(short)` | `(PlcMachineState)Get<short>(symbol)`; or better, use `IMachineOrchestrator.CurrentStatus` | `TwincatMachineOrchestrator` |
| Alarm | Do not subscribe yourself. Use `IActiveAlarmService.GetActiveAlarms()` and `ActiveAlarmsChanged` | - | `AudioShellViewModel` |
| Production values | Finished units: `IProductionRepository`. A counter: `typeof(int)` or `typeof(uint)` | - | `PlcEventCounter`, exercise 15 |
| Device status | `ILiveStatus.FollowStatus()` of the device | the device's status event | `TwincatAxisAdapter` |

### 23.3 Existing example of the full pattern

The Static & Dynamic tab, taking and releasing (`Shown` and `Hidden` are its `Activate` and `Deactivate`, section 39):

File: `Nova.Wpf.App/Calibrations/StaticDynamic/StaticDynamicView.xaml.cs`

```csharp
private void Shown()
{
    if (_following != null || App.PlcLive == null)
        return;

    App.PlcLive.ValueChanged += PlcValueChanged;
    App.PlcLive.LiveChanged += PlcLiveChanged;
    if (App.Machine != null)
        App.Machine.OnMachineStatusChanged += MachineStatusChanged;

    _following = App.PlcLive.Follow(new Dictionary<string, Type>
    {
        { PlcMode, typeof(short) },
        { PlcIteration, typeof(short) },
        { PlcBusy, typeof(bool) },
        { PlcDone, typeof(bool) },
        { PlcError, typeof(bool) },
        { PlcStep, typeof(short) },
        { PlcCount, typeof(short) },
        { PlcStatus, typeof(PlcString80) },
        { PlcReply, typeof(PlcString80) },
        { PlcRunMode, typeof(short) }
    });

    ShowStatus();
}
```

File: `Nova.Wpf.App/Calibrations/StaticDynamic/StaticDynamicView.xaml.cs`

```csharp
private void Hidden()
{
    if (_following == null)
        return;

    App.PlcLive.ValueChanged -= PlcValueChanged;
    App.PlcLive.LiveChanged -= PlcLiveChanged;
    if (App.Machine != null)
        App.Machine.OnMachineStatusChanged -= MachineStatusChanged;

    _following.Dispose();
    _following = null;
}
```

### 23.4 Prevent duplicates and leaks

| Mistake | Result | Protection |
|---|---|---|
| `Activate` twice | Two followers, only one released | `if (_following != null) return;` first |
| `+=` without `-=` | The handler runs twice after the second visit | Pair both in `Activate` / `Deactivate` |
| No `Dispose` | The PLC keeps sending for a hidden screen | Dispose in `Deactivate` |
| `Watch` in a screen | Never released | `Watch` only in services for the whole run |
| Work after leaving | Old values written to a hidden page | `if (_following == null) return;` in `Refresh` |

---

## 24. PLC-to-UI

### 24.1 Show a value

`PLC variable > symbol map > Follow > Changed > Refresh > property > binding`. Exercise 9 shows it with a DINT.

### 24.2 Show a state

| State shown by | How | Existing example |
|---|---|---|
| Colour | `DataTrigger` on a `bool` | `AlarmPopup`, exercise 10 |
| Text | `status.IsLive ? value : reason` | Log tab, Static & Dynamic |
| Button enabled | `CanExecute` from the state | `AudioShellViewModel.CanStart` |
| Icon | `AudioIcon` with `State` | Start / Pause / Stop |
| Alarm | Title turns red, pop-up | Log tab, `AlarmPopupHost` |
| On / off light | `StatusIndicator IsActive` | Manual device tabs |

Existing brushes: `Audio.Link.ConnectedBrush` (good), `Audio.Link.DisconnectedBrush` (bad), grey for "not known".

> Three states, not two: **on**, **off** and **not known**. A lamp that shows "off" while the PLC is away tells the operator something wrong. Show the connection text beside it, or grey the lamp out.

---

## 25. UI-to-PLC

### 25.1 The path

```text
Click -> Command -> check input -> ask -> service (Task.Run)
      -> name mapped? -> PLC live? -> write -> (read back) -> message -> the PLC reports the new state
```

### 25.2 Checks before a write

| Check | Where | Text (existing pattern) |
|---|---|---|
| Is the input a number in range? | ViewModel | "Please correct invalid values before saving." |
| Is the operator allowed? | ViewModel (`CanEdit`) | Button disabled |
| Is the machine in the right state? | ViewModel or service | "Homing cannot be started while the auto sequence is running." |
| Is the name mapped? | Service | "Start is not wired to the PLC: Commands.Start is blank in Data\PlcSymbols.json." |
| Is the PLC there? | Service | "the PLC at ... is not reachable or not in Run" |
| Is the command allowed? | **PLC** | Alarm or fail reason from the PLC |

---

## 26. Bidirectional Communication

A dropdown or switch that shows a PLC value **and** writes it has one danger: the *echo*.

```text
PLC sends 2 -> screen sets SelectedMode = Fast -> OnSelectedModeChanged -> writes 2 to the PLC -> ...
```

The guard, as in exercise 11 and in the page of section 39 (`_isShowingPlcValue`):

```csharp
_showingPlcValue = true;
try     { SelectedMode = ...; }      // change that comes from the PLC
finally { _showingPlcValue = false; }

partial void OnSelectedModeChanged(TrainingMode value)
{
    if (_showingPlcValue || value == null) return;   // not the operator: do not write
    _ = WriteModeAsync(value);
}
```

Second rule: when a write fails, put the control back to what the PLC has (`Refresh()`).

**Edit mode.** For a group of values use Edit and Save instead: while the operator edits, PLC values do not overwrite the fields. `DeviceSettingsViewModel` works this way.

| Pattern | Use for |
|---|---|
| Write at once with echo guard | One switch, one dropdown |
| Edit / Save / Cancel | Several values that belong together |
| Command plus separate status | Everything that moves |

---

## 27. Reusable Components and Patterns

### 27.1 Ready-made parts

| Part | File | Use |
|---|---|---|
| `AudioIcon` | `Nova.Wpf.UI` | `<components:AudioIcon Glyph="Running" State="{Binding RunningIconState}"/>` |
| `StatusIndicator` | `Nova.Wpf.UI` | On / off light with `IsActive` |
| `StatTile` | `Nova.Wpf.UI` | A labelled number |
| `Audio.*` styles | `Nova.Wpf.UI\Styles`, `Themes` | All controls |
| `BoolToVisibility` | Not global: each view declares it in its own resources. `AudioSettingsView` and `AudioShellView` use `AudioBoolToVisibilityConverter`, which also knows `ConverterParameter=invert` | `Visibility="{Binding IsX, Converter={StaticResource BoolToVisibility}}"` |
| `AudioPageViewModel` | `Nova.ViewModels\Pages\Shared` | Base of a page: login and level |
| `SettingsTabBase` | `Nova.ViewModels\Pages\Setting\Tabs` | Base of a Setting tab |
| `PlcDevicePanelViewModel` | `Nova.ViewModels\Pages\Manual\ThirdParty` | A complete device tab from a list of keys, no new view |
| `IDialogService` | `Nova.Abstractions` | Messages and questions |
| `PlcValues` | `Services\Twincat\Connection` | Type conversion |

### 27.2 The pattern catalogue

| To make... | Copy from | Files to touch | Change | Common mistake |
|---|---|---|---|---|
| A screen | Exercise 1 | ViewModel, view, `DataTemplates.xaml`, `App.xaml.cs` | Names | DataTemplate forgotten |
| A main tab | Exercise 1 | the same, `AppPageNames`, `AudioShellViewModel` | Glyph, login | Factory case forgotten |
| A child tab | Exercise 2 | ViewModel, view, `Tabs`, `TabControl.Resources` | Title, icon | PLC values never released |
| A Setting tab | Exercise 15 | ten places, section 12.2 | Title, level | `TabFor` forgotten: `OnShown` never runs |
| A button | Exercises 3, 4 | View, ViewModel | Method | No `NotifyCanExecuteChanged` |
| A PLC variable | Exercise 5 | JSON twice, `PlcSymbolMap.cs` | Name, type | Only the project's JSON changed |
| A read | Exercise 6 | Interface, service, ViewModel | Type | Called on the UI thread |
| A write | Exercise 7 | the same | Range, type | `double` written to a REAL |
| A subscription | Exercise 8 | the same | List of symbols | `int` used for INT |
| A live label | Exercise 9 | ViewModel, view | Format | Old value stays after a loss |
| An indicator | Exercise 10 | View | Colours | "Off" shown when unknown |
| A dropdown | Exercise 11 | ViewModel, view | Choices | Echo |
| A table | Exercise 12 | ViewModel, view | Columns | List rebuilt at every update: selection jumps |
| An alarm display | `LogTabViewModel`, `AudioShellViewModel` | ViewModel | - | Own subscription to the alarm list |
| A device tab | `ChillerControlViewModel` | one class in `ThirdPartyDeviceViewModels.cs`, `PlcSymbols.json`, `ManualViewModel` | Keys | Key in C# and in JSON spelled differently |

### 27.3 Example of real reuse: a device tab without a view

`DispenserControlViewModel` only names things. `PlcDevicePanelView` draws them.

File: `Nova.ViewModels/Pages/Manual/ThirdParty/ThirdPartyDeviceViewModels.cs`

```csharp
AddCommand("Start", "Start", "Play", isPrimary: true);
AddCommand("Stop", "Stop", "Square");
AddCommand("Reset error", "Reset", "RotateCcw");
```

`"Start"` (second text) is the key. The map gives the PLC member: `ThirdPartyDevices.Dispenser.Members.Start`. To add a value to such a tab: one line here, one entry in the map.

---

## 28. Application Configuration

### 28.1 Three places

| Place | Content | Read |
|---|---|---|
| `Nova.Wpf.App.exe.config` beside the exe (source: `App.config`) | Paths, addresses, switches | At start |
| Data folder (`TealDataDirectory`, default `C:\TEAL\Data`) | PLC card, symbol map, devices, recipes, settings | At start, some on opening a page |
| `NLog.config` beside the exe | Log files | At start |

### 28.2 Every key of `App.config`

Shipped value = the value in this copy of the source. Comments are shortened; the file has the full text.

| Key | Shipped value | What it does (from the comment in the file) |
|---|---|---|
| `MasterCardType` | `Twincat` | Controller family, surfaced through IMachineContext.MasterCardType. |
| `TealDataDirectory` | `C:\TEAL\Data` | Where the machine's configuration, recipes and settings are read from and saved to (same key and folder as V3). Blank = C:\TEAL\Data. The Data folder next to the exe holds the shipped defaults; on every start each one this folder ... |
| `CncHmiExe` | `D:\Beckhoff_Karthi\13-11-2026\2. CNC_HMI\2. CNC_HMI\Beckhoff.App.Shell.Core.exe` | Beckhoff's CNC HMI (Beckhoff.App.Shell.Core.exe), started by the button on Recipe > CNC. It is a separate program with its own settings (System\GeneralSettings.xml, including the PLC's AMS Net ID, and Log\) kept in its own ... |
| `LogFilePath` | `C:\TEAL_Log_Data` | Running-log folder opened by the Log nav entry (same key as V3) |
| `HiveEnabled` | `true` | HIVE REPORTING - Audio SW DFM v5.4 S1.1. HiveEnabled "false" is for a desk with no HIVE gateway: the machine state is worked out and written to the HIVE log, the alarm pop-up still asks for a badge, but nothing is sent. Set it to ... |
| `HiveGatewayUrl` | `http://localhost:5193` | HIVE REPORTING - Audio SW DFM v5.4 S1.1. HiveEnabled "false" is for a desk with no HIVE gateway: the machine state is worked out and written to the HIVE log, the alarm pop-up still asks for a badge, but nothing is sent. Set it to ... |
| `HiveMachineType` | `disp_ab` | HIVE REPORTING - Audio SW DFM v5.4 S1.1. HiveEnabled "false" is for a desk with no HIVE gateway: the machine state is worked out and written to the HIVE log, the alarm pop-up still asks for a badge, but nothing is sent. Set it to ... |
| `HiveSequence` | `0` | HIVE REPORTING - Audio SW DFM v5.4 S1.1. HiveEnabled "false" is for a desk with no HIVE gateway: the machine state is worked out and written to the HIVE log, the alarm pop-up still asks for a badge, but nothing is sent. Set it to ... |
| `HiveStateFile` | `C:\Hive\LatestHiveState.ini` | HIVE REPORTING - Audio SW DFM v5.4 S1.1. HiveEnabled "false" is for a desk with no HIVE gateway: the machine state is worked out and written to the HIVE log, the alarm pop-up still asks for a badge, but nothing is sent. Set it to ... |
| `HivePendingFile` | *(blank)* | HIVE payloads the gateway has not accepted are kept here and sent after a restart. Blank = HivePending.json beside HiveStateFile. |
| `HiveLimitsVersion` | `TEL_1.0.0.0_261227_DRY` | UNIT DATA (machine_data, DFM S1.2): one payload per finished unit, built from the PLC's unit record (PlcSymbols.json: Status.UnitDoneCount / UnitDoneSerial, UnitRecord), the Parameters of the symbol map, the consumables and ... |
| `HiveHashCheckOnMesError` | `downtime` | Each switch to Running asks MES to check the hash keys (CHECK_AUDIO_INFO, S3.6); no MesUrl, no check. When MES gives no usable answer (down, not JSON) "downtime" puts HIVE into downtime X02 "Failed to receive information from ... |
| `HiveUnitTimeoutMs` | `2000` | Each switch to Running asks MES to check the hash keys (CHECK_AUDIO_INFO, S3.6); no MesUrl, no check. When MES gives no usable answer (down, not JSON) "downtime" puts HIVE into downtime X02 "Failed to receive information from ... |
| `HiveUnitAttempts` | `3` | Each switch to Running asks MES to check the hash keys (CHECK_AUDIO_INFO, S3.6); no MesUrl, no check. When MES gives no usable answer (down, not JSON) "downtime" puts HIVE into downtime X02 "Failed to receive information from ... |
| `connectionString` | *(server and database of the site)* | TEAL_Master database for alarm history, production, shift and reports. Leave blank to fall back to the CSV data access. |
| `TerminalName` | `ITKS_E03-4FT-01B_1_STATION68` | ACCESS CONTROL - Audio SW DFM v5.4 slide 52. TerminalName identifies THIS terminal to the access check and is part of every request, so a badge valid on one station is not valid on the next. Format is the slide's: ... |
| `SoftwareType` | `Main` | ACCESS CONTROL - Audio SW DFM v5.4 slide 52. TerminalName identifies THIS terminal to the access check and is part of every request, so a badge valid on one station is not valid on the next. Format is the slide's: ... |
| `MesUrl` | *(blank)* | MES WebAPI: the GetCmdResult address, e.g. http://10.32.16.114/api/Assy/GetCmdResult (a bare http://10.32.16.114 has the path added). Used for the badge check when the Setting page's Access Control tab has "Access Control with ... |
| `MesStateUrl` | *(blank)* | MES MACHINE STATE (S1.1.2): every HIVE state change is also posted to MES. MesStateUrl blank = MesUrl's host + /api/machine/collmachinestatefromcard. MesMachineName is machine_Name, the ICT process station id (e.g. BE010; blank = ... |
| `MesMachineName` | *(blank)* | MES MACHINE STATE (S1.1.2): every HIVE state change is also posted to MES. MesStateUrl blank = MesUrl's host + /api/machine/collmachinestatefromcard. MesMachineName is machine_Name, the ICT process station id (e.g. BE010; blank = ... |
| `MesLineName` | *(blank)* | MES MACHINE STATE (S1.1.2): every HIVE state change is also posted to MES. MesStateUrl blank = MesUrl's host + /api/machine/collmachinestatefromcard. MesMachineName is machine_Name, the ICT process station id (e.g. BE010; blank = ... |
| `PictureRecordFolder` | `D:\Pic_Upload_Record` | PICTURE UPLOAD QUANTITY CHECK (T5). PictureRecordFolder is where Pic_Upload_Record is written, one CSV per day. Process.PictureDispensingStop (Data\PlcSymbols.json) is the PLC BOOL that receives "dispensing control" (TRUE = the ... |
| `UnitImageFolder` | *(blank)* | UNIT IMAGES (T5, DFM slides 19 and 20). UnitImageFolder is where the vision software saves a unit's AOI images: every image under it whose file name, or whose folder's name, contains the unit's serial number is counted (Picture ... |
| `UnitImageZipFolder` | *(blank)* | UNIT IMAGES (T5, DFM slides 19 and 20). UnitImageFolder is where the vision software saves a unit's AOI images: every image under it whose file name, or whose folder's name, contains the unit's serial number is counted (Picture ... |
| `HiveNgScope` | `gantry` | NG COUNTING (T6, Option 1): HiveNgConsecutiveLimit NG units in a row, or HiveNgTotalLimit in total, put the machine down (P99DSOO-01 "Consecutive Error"); an NG below that is a pop-up and the buzzer (Process.NgWarningBuzzer). ... |
| `HiveNgConsecutiveLimit` | `3` | NG COUNTING (T6, Option 1): HiveNgConsecutiveLimit NG units in a row, or HiveNgTotalLimit in total, put the machine down (P99DSOO-01 "Consecutive Error"); an NG below that is a pop-up and the buzzer (Process.NgWarningBuzzer). ... |
| `HiveNgTotalLimit` | `5` | NG COUNTING (T6, Option 1): HiveNgConsecutiveLimit NG units in a row, or HiveNgTotalLimit in total, put the machine down (P99DSOO-01 "Consecutive Error"); an NG below that is a pop-up and the buzzer (Process.NgWarningBuzzer). ... |
| `ValveSnCheckMinutes` | `5` | VALVE SN CHECK (S3.1 PD-04): for a valve model with an internal SN the controller's SN is read every ValveSnCheckMinutes on the clock and compared with the recorded one. A mismatch or a failed read is downtime G05DSVP-01. 0 ... |
| `EarlyWarningClose` | `card` | EARLY WARNING (S17): "card" = a Level 3 card, checked with MES, closes the pop-up and changes the enable switch (AE / HIVE stations); "confirm" = a Confirm button only (URP / ME stations). |
| `HiveDryRunSiCode` | `TEAL` | 24-HOUR DRY RUN (S4.1, FAT remote qualification). HiveDryRunSiCode is the SI code the two DLLs (UUID.dll, UMSID.dll, beside the exe) are called with. Blank = the dry run cannot be enabled. |
| `DryRunFixtureId` | `TEST151551` | Fixed values for the 24-hour dry run ONLY, until the PLC's DryRun log gives them. DryRunFixtureId = fixture_id of every unit DryRunFailureCode = failure_code of every FAILED unit (a passed unit is always NA) Blank = the key is ... |
| `DryRunFailureCode` | *(blank)* | Fixed values for the 24-hour dry run ONLY, until the PLC's DryRun log gives them. DryRunFixtureId = fixture_id of every unit DryRunFailureCode = failure_code of every FAILED unit (a passed unit is always NA) Blank = the key is ... |
| `DryRunDummyValues` | `True` | Dummy values for the 24-hour dry run. "true" = a parameter the machine does not give is written into the Remote Qualification log from Data\DryRunDummyValues.json. A real value is always kept, HIVE is never sent a dummy, and ... |
| `DryRunBlobFile` | `C:\TEAL\Blob\{unit_sn}_1B788_ITKS_E03-4FT-01B_BE040__{time}.zip` | Blob file of the 24-hour dry run, for the Remote Qualification log only. {unit_sn} and {time} are filled in for each unit, and only the file name is written, as ICT wants it. The file is not opened, not made and not sent to HIVE. ... |
| `BadgeUidLength` | *(blank)* | Nominal length of a badge UID (slide 37: "checks the character string length ... to confirm that it is nominal"). One number, e.g. "10", or a range, e.g. "8-10". A swipe of any other length is refused and cleared. Blank accepts 3 ... |
| `VisionImageFolder` | *(blank)* | VISION PAGE (slide 61): the folder the vision software saves its images to. The page shows the VisionImageCount images in it (or in any folder below it) that were modified last, newest first; no folder per camera is needed. ... |
| `VisionImageCount` | `6` | VISION PAGE (slide 61): the folder the vision software saves its images to. The page shows the VisionImageCount images in it (or in any folder below it) that were modified last, newest first; no folder per camera is needed. ... |
| `AlarmPopupCloseLevel` | `1` | ALARM POP-UP (slide 50). Whose badge may close it: 1 = any operator (DFM v5.4 slide 50), 2 = Level 2 or 3 only (the Alarm page spec). Open question Q8 with AME. |
| `AlarmPopupClosable` | `true` | The pop-up only appears while HIVE is enabled (HiveEnabled, or the HIVE Control tab), one pop-up per alarm. AlarmPopupClosable: true = the pop-up has an X in its title bar and can be closed without Confirm (nothing is reported to ... |
| `BypassAccessLevels` | `true` | COMMISSIONING ONLY. "true" opens the Config and Settings pages to everyone as Level 3, with or without a login; Home, Alarm, Data and Vision are unaffected. Set to "false" (or delete the key) before the machine ships. |
| `PtpIterationCount` | `100` | Manual > Axis point-to-point limits, same keys and values as Master.UI: the largest iteration count the operator may command, and the digit limit of the box it is typed into, and the longest wait between moves in seconds. ... |
| `PPCIterationLen` | `3` | Manual > Axis point-to-point limits, same keys and values as Master.UI: the largest iteration count the operator may command, and the digit limit of the box it is typed into, and the longest wait between moves in seconds. ... |
| `PtpWaitingTime` | `120` | Manual > Axis point-to-point limits, same keys and values as Master.UI: the largest iteration count the operator may command, and the digit limit of the box it is typed into, and the longest wait between moves in seconds. ... |
| `ManualPositionLimit` | `99999` | Manual > Axis point-to-point limits, same keys and values as Master.UI: the largest iteration count the operator may command, and the digit limit of the box it is typed into, and the longest wait between moves in seconds. ... |
| `TargetYieldPercent` | `80.0` | Data > Yield: the target line, in percent. Set it to the yield target agreed for the station; leave it blank to draw no line. |
| `RetentionDaysForCSV` | `30` | Master.Scheduler (Quartz), as in V3. Every *.csv under LogFilePath older than RetentionDaysForCSV is deleted (checked every 2 minutes); the database rows past RetentionDaysFor* are deleted daily at 23:30, with the OEE rows from ... |
| `RetentionDaysForProductionData` | `100` | Master.Scheduler (Quartz), as in V3. Every *.csv under LogFilePath older than RetentionDaysForCSV is deleted (checked every 2 minutes); the database rows past RetentionDaysFor* are deleted daily at 23:30, with the OEE rows from ... |
| `RetentionDaysForCustomLogData` | `100` | Master.Scheduler (Quartz), as in V3. Every *.csv under LogFilePath older than RetentionDaysForCSV is deleted (checked every 2 minutes); the database rows past RetentionDaysFor* are deleted daily at 23:30, with the OEE rows from ... |
| `RetentionDaysForAlarmData` | `100` | Master.Scheduler (Quartz), as in V3. Every *.csv under LogFilePath older than RetentionDaysForCSV is deleted (checked every 2 minutes); the database rows past RetentionDaysFor* are deleted daily at 23:30, with the OEE rows from ... |
| `RetentionDaysForShiftStatusData` | `100` | Master.Scheduler (Quartz), as in V3. Every *.csv under LogFilePath older than RetentionDaysForCSV is deleted (checked every 2 minutes); the database rows past RetentionDaysFor* are deleted daily at 23:30, with the OEE rows from ... |
| `RetentionDaysForHealthData` | `10` | Master.Scheduler (Quartz), as in V3. Every *.csv under LogFilePath older than RetentionDaysForCSV is deleted (checked every 2 minutes); the database rows past RetentionDaysFor* are deleted daily at 23:30, with the OEE rows from ... |
| `RetentionDaysForGlueData` | `100` | [GlueWeighingData] / [GlueHealthData] (Master.DB.Scripts\GlueData.sql); at least 7 is kept, HIVE reads the last week of weighings. |
| `StatusRefreshSeconds` | `300` | Shift status and OEE refresh, seconds. |
| `IdealCycleTime` | `9` | OEE Performance = (units x IdealCycleTime) / runtime. Seconds per unit (V3's value). |

### 28.3 Files of the data folder that the UI uses

| File | Content |
|---|---|
| `CardsConfiguration.json` | PLC address and block names |
| `PlcSymbols.json` | PLC variable names |
| `Servos.json`, `Steppers.json`, `Cylinders.json`, `Vacuums.json` | Devices of the Manual tabs |
| `CCDs.json`, `Scanners.json`, `Robots.json` | Cameras, scanners, robots |
| `Config.csv` | Digital inputs and outputs |
| `Gantry.json`, `CncChannel1Recipe.csv`, `CncChannel2Recipe.csv`, `RobotRecipe.json` | Recipes |
| `Calibration\*.csv`, `Calibration\*.json` | Calibration tables |
| `Settings\*.json` | What the Setting page saves |
| `AccessDatabase.json` | Badges. **Private: never copy into tickets or documents** |

### 28.4 Set up another computer

1. Install the requirements of section 3.
2. Copy the published application folder (section 31).
3. Start once. The data folder is created and filled.
4. Close. Edit in the data folder: `CardsConfiguration.json` (`ConnectionId`), then the device files if the machine differs.
5. Edit `Nova.Wpf.App.exe.config`: `connectionString`, `TerminalName`, `Hive...`, `Mes...`, folders, `CncHmiExe`.
6. Add the ADS route on both sides.
7. Create the database, or point to the existing one.
8. For production: `BypassAccessLevels` = `false`, `HiveEnabled` = `true`.
9. Start and read the startup warnings. Each one names the setting that is missing.

`connectionString` uses *Integrated Security* (the Windows account), so no password is stored. **Keep it that way.** Do not write a user name and password into the file.

---

## 29. Logging and Exception Handling

### 29.1 Write a log line

```csharp
Logger.WriteLog(LogType.Info, "PLC", "Training", "Start pressed.", string.Empty);
Logger.WriteLog(LogType.Error, "PLC", "Training", "The mode could not be written: " + ex.Message, ex.ToString());
```

Parameters: type, module, station, message, error details. Namespace: `Teal.Library.Log`.

| `LogType` | NLog logger | Use |
|---|---|---|
| `Error` | `ErrorLog` | Something failed |
| `Info`, `MachineLog` | `MachineLog` | Normal events |
| `RunningLog` | `RunningLogger` | PLC sequence steps, the Log tab |
| `AlarmError` | `AlarmLog` | Alarms |
| `CycleTime`, `Cpk`, `Grr`, `DryRun`, `DummyRun` | logger of the same kind | Measurement runs |

`NLog.config` gives each logger its file. The folder is `LogFilePath` (default `C:\TEAL_Log_Data`). **A logger name without a rule writes nothing**, because there is no `*` rule.

`Nova.ViewModels` cannot use `Logger`. Log in the service, or through an interface such as `IAccessLog`.

### 29.2 Rules for exceptions

1. Catch where you can say something useful, normally the command in the ViewModel.
2. Show `ex.Message`, log `ex.ToString()`.
3. Never write an empty `catch`.
4. A failure that repeats, such as a write every 500 ms, is logged once (see `TwincatHmiHeartbeat._failed`).
5. `async void` only for event handlers. A command uses `Task`.

### 29.3 The last net

`App.OnStartup` attaches `DispatcherUnhandledException` and `UnhandledException`. Both write `Crash.log` beside the exe, show "The application hit an unrecoverable error and has to close." and run the normal shutdown.

---

## 30. Error Handling and Troubleshooting

First look at three places: the message on screen, the Error log in `C:\TEAL_Log_Data`, and `Crash.log` beside the exe.

| Problem | Possible Cause | File/Class to Check | Troubleshooting Steps | Solution |
|---|---|---|---|---|
| 1. Application does not start | "Fatal Error during Application Startup: There is no usable PLC card in Data\CardsConfiguration.json" | `MachineConfiguration`, data folder | Read the lines below the message; open the file in the data folder | Correct the JSON or delete the file and start again to get the default |
| | "Fatal Error ...: Object reference not set to an instance of an object" after `PlcSymbols.json` was edited | `PlcSymbolMap.Load`, `App.BuildSequences` | Check the JSON for a missing comma or bracket. A file that cannot be parsed leaves `Sequences` null, and the start stops there | Correct the JSON. Compare with the project's copy |
| | "Fatal Error" about a file or assembly that could not be loaded | exe folder, `Nova.Wpf.App.exe.config` | Was it built with a normal Build? Are all DLLs there? | Clean, then Build the solution. Do not copy single DLLs |
| | Build stops: "obj\project.assets.json was restored in another folder or on another PC" | `Directory.Build.targets` | The source was copied with `obj` | Restore packages, build again |
| 2. Main window does not load | An exception in `ConfigureServices`, or a service cannot be created | `App.xaml.cs` | Run in Visual Studio with *Break on all exceptions* | Register the missing service; correct the constructor |
| | XAML error: "Cannot find resource named ..." | the view, `App.xaml` | Read the line number in the exception | Correct the key; keep the merge order of `App.xaml` |
| 3. Tab does not appear | Level too low, or `IsPresent` / `IsAvailable` is false | `AudioSettingsViewModel.BuildTabs` | Log in at Level 3; check the condition | Map the PLC names; correct the condition |
| | Main tab: `NavItems.Add` missing | `AudioShellViewModel` | Search the name | Add the item |
| 4. Tab page is blank or shows a class name | No `DataTemplate` | `DataTemplates.xaml` or the view's `TabControl.Resources` | A class name on screen means exactly this | Add the template |
| | Pattern A: `Visibility` binding wrong | `AudioSettingsView.xaml` | Output window: "BindingExpression path error" | Correct the property; add `nameof(Is...Tab)` to `_selectedTab` |
| 5. Button does not work | It is grey: `CanExecute` is false | the ViewModel | Breakpoint in `Can...` | Call `NotifyCanExecuteChanged()` when the condition changes |
| | Not grey, no reaction: binding path wrong | the view | Output window: "BindingExpression path error: 'StartCommand' property not found" | Correct the name or the `DataContext` |
| 6. Event handler is not triggered | Handler not attached, or another control swallows the event | the `.xaml` | Is the attribute there? For the mouse use the `Preview...` event | Attach it; a click uses `Command` |
| 7. Backend method is not called | `Confirm` was answered "No", a check returned early, or the service is `null` | the ViewModel | Breakpoint on the first line, then step | Correct the check; pass the service to the constructor |
| 8. TwinCAT connection fails | "ADS connect to ... failed: ..." wrong AMS Net ID, no route, router not running | `CardsConfiguration.json` in the data folder | Section 18.3 | Correct ID and routes |
| | "the PLC is in Config, not Run" | PLC | TwinCAT icon | Start the PLC |
| 9. Variable cannot be read | "N PLC variable(s) named in Data\PlcSymbols.json do not exist in the PLC" | `PlcSymbols.json`, `PlcSymbolCheck` | Find the name in XAE | Correct the name, or leave it blank |
| | "... is blank in Data\PlcSymbols.json" | the file in the **data folder** | Is your entry there? | Add it |
| 10. Variable cannot be written | Wrong C# type or size | the service | Compare with table 19.4 | Cast: `(short)`, `(float)` |
| | The value jumps back | PLC program | The PLC writes the variable itself in each cycle | Agree another variable with the PLC developer |
| 11. Subscription gets no updates | Not followed, or followed with a wrong type | the service's list, `Get<T>` | Log `TryGet` result; compare the types in `Follow` and `Get` | Same type in both |
| | "... is N bytes but X is M (the PLC struct and X must declare the same fields in the same order)" | `Services\Twincat\HmiDisplay` | Compare field by field | Change the C# struct |
| 12. UI does not refresh | The property does not raise a change | the ViewModel | Is it `[ObservableProperty]`? Is the field assigned instead of the property? | Write to the property `CountText`, not to `_countText` |
| 13. Incorrect data type | `InvalidCastException`, or the value is always 0 | `Get<T>`, `ReadSymbol` | `ReadSymbol` returns `short` for INT: `(int)value` fails | `Convert.ToInt32(value)` |
| 14. UI thread exception | "The calling thread cannot access this object because a different thread owns it" | the handler of `Changed` / `ValueChanged` | The call stack shows no dispatcher | `_ui.Post(...)`, section 16.2 |
| 15. Duplicate subscriptions | `Activate` without guard, `+=` without `-=` | the ViewModel | Breakpoint in the handler: called twice for one change? | Section 23.4 |
| 16. Communication timeout | Network, PLC overloaded, breakpoint in the PLC | network, XAE | Ping; look at the PLC cycle time | Correct the network; do not poll |
| 17. PLC disconnected | "PLC not connected or not in Run" | `PlcSubscriptions.NotLiveReason` | It tries again every 5 s | Nothing in the HMI. If a screen keeps old values, correct its `Refresh` (exercise 14) |
| 18. Crash during shutdown | A timer or handler works after the container was disposed | `App.RunShutdown`, the service | `Crash.log` | Stop your service in `RunShutdown` before `PlcSubscriptions.Stop()`, or make it `IDisposable` |

---

## 31. Build and Deployment

### 31.1 Build

| Way | Do |
|---|---|
| Visual Studio | Build > Build Solution |
| Command line (Developer PowerShell) | `msbuild Odyssey.Master.Beckhoff.sln -restore -p:Configuration=Release` |

Result: `Nova.Wpf.App\bin\<Configuration>\net472\Nova.Wpf.App.exe` with all DLLs, `NLog.config`, the `Data` folder and the three `Strings*.resx` files (translations are loose files, not inside the exe).

### 31.2 Release checklist

| No. | Check |
|---|---|
| 1 | All changes are reviewed and committed |
| 2 | Release build without errors |
| 3 | Tests of section 32 done, results written down |
| 4 | `BypassAccessLevels` is `false`, `HiveEnabled` is `true` |
| 5 | No training page, no training symbols, no test address in the release |
| 6 | New entries of `PlcSymbols.json` listed for the machine's own file |
| 7 | The PLC program that has the new variables is on the machine |
| 8 | SQL scripts for new tables listed |

### 31.3 Install or update a machine

1. Agree a time. The machine must stand still.
2. Close the application.
3. **Back up** the old application folder and the data folder.
4. Copy the complete new application folder. Do not mix old and new files.
5. Copy the machine's own values into the new `Nova.Wpf.App.exe.config`.
6. Merge new entries into the data folder's `PlcSymbols.json` and device files. The application adds missing **files**, never missing **entries**.
7. Start. Read the warnings.
8. Do the approved commissioning test.
9. **Going back:** close, restore both folders, start.

### 31.4 Send the source to another PC

Delete `bin`, `obj` and `.vs`. Keep `packages\`, `LocalNugetRepository\`, `References\` and `NuGet.config`. Extract to a short path. A new package must be restored once with internet before you pack.

---

## 32. Testing and Validation

> **Never** test a command that can move something on live equipment without an approved commissioning and safety procedure. Use a simulator or a controlled test environment.

There is no automated test project. **Recommended:** add one for the ViewModels. They need no WPF and no PLC: give them a fake service, as the check of the exercises did.

### 32.1 Three levels

| Level | With | Checks |
|---|---|---|
| 1. Desk, no PLC | Only the application | Pages open, texts, validation, "not available" states |
| 2. Desk, local PLC runtime | TwinCAT on your PC with test variables | Read, write, follow, loss of connection |
| 3. Machine | Approved procedure, safety person | Movement, interlocks |

### 32.2 Test cases

| No. | Function | Do | Expected | Level |
|---|---|---|---|---|
| T1 | Start without PLC | Start with TwinCAT stopped | Window opens, warning with the reason, no invented values | 1 |
| T2 | Navigation | Open all six pages twice | Each page opens, state is kept | 1 |
| T3 | Login levels | Log in at Level 1, 2, 3 (bypass off) | Tabs and buttons as in section 9 | 1 |
| T4 | Logout and close | Close while signed in, answer Yes, close again | Logged out first, then closed | 1 |
| T5 | Language | Change the language | All translated texts change | 1 |
| T6 | Blank mapping | Look at Homing while `HomingStart` is blank | Not available, with the reason | 1 |
| T7 | Broken symbol file | Remove a comma in a **copy** of the data folder | The start stops with a message (row 1 of section 30). Correct it afterwards | 1 |
| T8 | Invalid input | Enter text in a number field and save | Refused, nothing written | 1 |
| T9 | Connection | Start the PLC after the application | Values appear within about 5 s | 2 |
| T10 | Connection loss | Stop the PLC while a live tab is open | Dashes or reason, buttons grey. After the restart the values return | 2 |
| T11 | Start / Pause / Stop | Watch `MAIN.bStartPb` in XAE and click | TRUE for 200 ms, then FALSE | 2 |
| T12 | Machine state | Change the state in the test PLC | Icons and chip follow | 2 |
| T13 | Alarm | Raise a test alarm | Pop-up, Log tab turns red, database row | 2 |
| T14 | Manual mode | Open Setting > Manual, then leave | `bManualSelect` TRUE, then FALSE | 2 |
| T15 | Device Settings | Edit, Save | `eRequest` written, mode read back | 2 |
| T16 | Digital IO | Switch an output of the test PLC | The output changes, the indicator follows | 2 |
| T17 | Recipe save | Change a value, Save | File and PLC table equal, `bLoaded` TRUE | 2 |
| T18 | Calibration save | Edit, Save | File written, `bSaveDone` | 2 |
| T19 | Release of live values | Open and leave a tab ten times | The handler still runs once per change | 2 |
| T20 | Database away | Start without `connectionString` | "No connectionString in App.config, so there is no database ...". The rest works | 1 |
| T21 | Shutdown | Close with Manual open | Manual mode released, no `Crash.log` | 2 |
| T22 | Jog | Press, release, press and move the pointer away | The axis stops on release **and** on leaving | 3 |
| T23 | Axis enable, home, move | One axis, low speed | As in the procedure | 3 |
| T24 | Cylinder, vacuum, stepper | Each function once | Feedback matches the command | 3 |
| T25 | Dispenser, scale, chiller, laser | Each function once, approved | As in the device manual | 3 |
| T26 | 5-axis and 9-point calibration | Approved procedure | Result file written | 3 |
| T27 | HIVE | With a test gateway | See [SOP_HIVE.md](SOP_HIVE.md) | 2 |

### 32.3 Test your own change

1. The normal case works.
2. Wrong input is refused.
3. "No" in the question changes nothing.
4. PLC away: clear message, no freeze.
5. Blank mapping: "not available".
6. Leave and return: one update per change.
7. Close the application while your screen is open.
8. Log in at a lower level.

---

## 33. Practical Exercises

Exercises 1 to 14 build one page, **Training**, step by step. Exercise 15 builds a complete Setting tab. Do them in order: each starts where the one before ended.

```text
+------------------------------------------------------+
| Training page                                        |
| [Monitor][Setup]                       exercise 2    |
|                                                      |
| Monitor                                              |
| PLC connected                          exercise 14   |
| [ Test ]              Clicked 1 times  exercise 3    |
| [ Start ]             Start request... exercise 4, 5 |
| [ Read temperature ]  21.5 °C          exercise 6    |
| Part count            6                exercise 8, 9 |
| Lamp                  (o)              exercise 10   |
| No. | Value                            exercise 12   |
|  1  | 1.000                                          |
+------------------------------------------------------+
  Setup tab: set point (exercise 7) and mode dropdown (exercise 11)
```

### 33.0 Before you begin

1. Work on your own branch: `git switch -c training/<your-initials>`. **Never merge the training page into `main`.**
2. Use the training data folder and the PLC runtime on your own PC (section 4, steps 6 to 8).
3. From exercise 5 on you need these variables **in a PLC project of your own**. They do not exist in the machine's PLC. Create two global variable lists in TwinCAT XAE, build, activate, and set the PLC to Run:

   ```iecst
   // GVL_Training
   VAR_GLOBAL
       bStart       : BOOL;
       fTemperature : REAL := 21.5;
       fSetPoint    : REAL;
       nCount       : DINT;
       bLampOn      : BOOL;
       nMode        : INT;
       aValues      : ARRAY[1..3] OF REAL;
   END_VAR

   // GVL_LineCounter
   VAR_GLOBAL
       nCount   : DINT;
       bRunning : BOOL;
       bReset   : BOOL;
   END_VAR
   ```

   A global variable list whose attribute `qualified_only` is set, or not set, can both be reached by `GVL_Training.bStart`. Change values by hand in the online view to play the machine.
4. The file allows `//` comments and a comma after the last entry.
5. **From exercise 5 on, every change to `PlcSymbols.json` must be made in two files:** the project's file and the one in your data folder (`C:\TEAL\DataTraining\PlcSymbols.json`).
6. Without a PLC you can still do all exercises. You then see the "not connected" behaviour only.

**No exercise moves a machine**, as long as you stay on your own runtime.

General rules for all exercises:

- *New file*: right-click the folder > Add > Class (or User Control (WPF)), then replace the whole content with the code. SDK-style projects take new files automatically.
- *Change*: find the unmarked lines, then add the `+` lines at that place.
- After each exercise: build, run, test, commit on your branch.

Three problems can happen in every exercise:

| Problem | Solution |
|---|---|
| Red names in the editor, but the build is good | Close and open the solution once |
| "type or namespace could not be found" | Compare the `using` lines and the namespace with the code |
| A change of `PlcSymbols.json` has no effect | You changed only the project's file. Change the data folder's file too |

---

### Exercise 1 - Create a new main tab

**Objective.** A seventh button in the bar opens an empty page "Training page".

**Prerequisites.** Section 4 done. Sections 8 and 11 read.

**Files to inspect.** `AudioShellViewModel.cs`, `WpfNavigationService.cs`, `DataTemplates.xaml`, `AudioVisionViewModel.cs` (a small existing page).

**Steps**

1. Add `Training` to the enum.
2. Create the ViewModel, then the view with its `.xaml.cs`.
3. Add the two namespaces and the template to `DataTemplates.xaml`.
4. Register the ViewModel and add the factory case in `App.xaml.cs`.
5. Add the button in `AudioShellViewModel.cs`.

**Files to create** (3): `Nova.ViewModels/Pages/Training/TrainingViewModel.cs`, `Nova.Wpf.App/Views/Pages/Training/TrainingView.xaml`, `Nova.Wpf.App/Views/Pages/Training/TrainingView.xaml.cs`

**Files to modify** (4): `Nova.Abstractions/Data/AppPageNames.cs`, `Nova.ViewModels/Shells/AudioShellViewModel.cs`, `Nova.Wpf.App/App.xaml.cs`, `Nova.Wpf.App/DataTemplates.xaml`

**Code 1.1 - change** `Nova.Abstractions/Data/AppPageNames.cs`

```diff
         Data,
         Vision,
         Settings,
+        Training,
 
         // Hosted inside the pages above; never routed to directly.
         Manual,
```

**Code 1.2 - new file** `Nova.ViewModels/Pages/Training/TrainingViewModel.cs`

```csharp
using Nova.Abstractions.Data;
using Nova.Abstractions.Services;
using Nova.ViewModels.Pages.Audio;

namespace Nova.ViewModels.Pages.Training
{
    /// <summary>The Training page: one main tab of the indicator bar.</summary>
    public sealed class TrainingViewModel : AudioPageViewModel
    {
        public TrainingViewModel(IAppSession session)
            : base(session)
        {
        }

        public override AppPageNames PageName => AppPageNames.Training;

        public string Heading => "Training page";
    }
}
```

**Code 1.3 - new file** `Nova.Wpf.App/Views/Pages/Training/TrainingView.xaml`

```xml
<UserControl x:Class="Nova.Wpf.App.Views.Pages.Training.TrainingView"
             xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
             xmlns:trainingVm="clr-namespace:Nova.ViewModels.Pages.Training;assembly=Nova.ViewModels"
             xmlns:local="clr-namespace:Nova.Wpf.App.Views.Pages.Training"
             FontFamily="{DynamicResource Audio.FontFamily}"
             Background="Transparent">
    <Grid Margin="16">
        <Grid.RowDefinitions>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="*"/>
        </Grid.RowDefinitions>

        <TextBlock Grid.Row="0" Style="{StaticResource Audio.Title2}" Text="{Binding Heading, Mode=OneWay}" Margin="0,0,0,12"/>
    </Grid>
</UserControl>
```

**Code 1.4 - new file** `Nova.Wpf.App/Views/Pages/Training/TrainingView.xaml.cs`

```csharp
using System.Windows.Controls;

namespace Nova.Wpf.App.Views.Pages.Training
{
    public partial class TrainingView : UserControl
    {
        public TrainingView()
        {
            InitializeComponent();
        }
    }
}
```

**Code 1.5 - change** `Nova.ViewModels/Shells/AudioShellViewModel.cs`

```diff
             NavItems.Add(new AudioNavItem(AppPageNames.Data, "Data", "Data", false));
             NavItems.Add(new AudioNavItem(AppPageNames.Vision, "Vision", "Vision", false));
             NavItems.Add(new AudioNavItem(AppPageNames.Settings, "Setting", "Setting", loginGated));
+            NavItems.Add(new AudioNavItem(AppPageNames.Training, "Vision", "Training", false));
 
             ApplyProfile();
             if (_profile != null)
```

**Code 1.6 - change** `Nova.Wpf.App/DataTemplates.xaml`

```diff
                     xmlns:authVm="clr-namespace:Nova.ViewModels.Auth;assembly=Nova.ViewModels"
                     xmlns:authViews="clr-namespace:Nova.Wpf.App.Views.Auth"
                     xmlns:audioVm="clr-namespace:Nova.ViewModels.Pages.Audio;assembly=Nova.ViewModels"
-                    xmlns:audioViews="clr-namespace:Nova.Wpf.App.Views.Pages.Audio">
+                    xmlns:audioViews="clr-namespace:Nova.Wpf.App.Views.Pages.Audio"
+                    xmlns:trainingVm="clr-namespace:Nova.ViewModels.Pages.Training;assembly=Nova.ViewModels"
+                    xmlns:trainingViews="clr-namespace:Nova.Wpf.App.Views.Pages.Training">
 
     <!-- Shell Mapping -->
     <DataTemplate DataType="{x:Type shellsVm:AuthShellViewModel}">
   ...
         <audioViews:AudioSettingsView />
     </DataTemplate>
 
+    <DataTemplate DataType="{x:Type trainingVm:TrainingViewModel}">
+        <trainingViews:TrainingView />
+    </DataTemplate>
     <DataTemplate DataType="{x:Type authVm:LoginViewModel}">
         <authViews:LoginView />
     </DataTemplate>
```

**Code 1.7 - change** `Nova.Wpf.App/App.xaml.cs`

```diff
             services.AddSingleton<Nova.ViewModels.Pages.Recipe.CncPostInspectionViewModel>();
             services.AddSingleton<Nova.ViewModels.Pages.Audio.CncTabViewModel>();
             services.AddSingleton<AudioSettingsViewModel>();
+            services.AddSingleton<Nova.ViewModels.Pages.Training.TrainingViewModel>();
 
             //    Home: the manual GUI is on the Setting page's Manual tab.
             //    A source that is not registered is passed as null, and its panel says
   ...
                         return sp.GetRequiredService<AudioVisionViewModel>();
                     case AppPageNames.Settings:
                         return sp.GetRequiredService<AudioSettingsViewModel>();
+                    case AppPageNames.Training:
+                        return sp.GetRequiredService<Nova.ViewModels.Pages.Training.TrainingViewModel>();
 
                     default:
                         throw new ArgumentOutOfRangeException(nameof(pageName), pageName,
```

**Explanation.** `AppPageNames` is the key that connects the button, the factory and the page. The template connects ViewModel and view. The icon "Vision" is used a second time, because no training icon exists.

**Expected result.** Seven page buttons. The last one opens the text "Training page".

**Testing.** Click Training, Home, Training. Start again and look whether Home is still the first page.

**Common errors.** Class name shown as text: template missing. "Not a navigable page ...": factory case missing. No button: step 5.

**Troubleshooting.** Breakpoint in `WpfNavigationService.NavigateTo`. Is it reached? Which type does the factory return?

---

### Exercise 2 - Create a new page inside an existing tab

**Objective.** The Training page gets two child tabs, Monitor and Setup.

**Prerequisites.** Exercise 1.

**Files to inspect.** `ManualViewModel.cs`, `ManualView.xaml`, `TabItemViewModel.cs`.

**Steps**

1. Create both child ViewModels and both views.
2. Make `TrainingViewModel` a tab host: `partial`, `ITabHost`, `Tabs`, `SelectedTab`.
3. Put a `TabControl` with two templates into `TrainingView.xaml`.

**Files to create** (6): `Nova.ViewModels/Pages/Training/TrainingMonitorViewModel.cs`, `Nova.ViewModels/Pages/Training/TrainingSetupViewModel.cs`, `Nova.Wpf.App/Views/Pages/Training/TrainingMonitorView.xaml`, `Nova.Wpf.App/Views/Pages/Training/TrainingMonitorView.xaml.cs`, `Nova.Wpf.App/Views/Pages/Training/TrainingSetupView.xaml`, `Nova.Wpf.App/Views/Pages/Training/TrainingSetupView.xaml.cs`

**Files to modify** (2): `Nova.ViewModels/Pages/Training/TrainingViewModel.cs`, `Nova.Wpf.App/Views/Pages/Training/TrainingView.xaml`

**Code 2.1 - new file** `Nova.ViewModels/Pages/Training/TrainingMonitorViewModel.cs`

```csharp
using System;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nova.Abstractions.Services;
using Nova.ViewModels.Common;

namespace Nova.ViewModels.Pages.Training
{
    /// <summary>The Training page's Monitor tab: buttons and live values.</summary>
    public sealed partial class TrainingMonitorViewModel : ObservableObject, IActivatableTab
    {
        private readonly IDialogService _dialog;

        public TrainingMonitorViewModel(IDialogService dialog)
        {
            _dialog = dialog;
        }

        /// <summary>The tab came on screen.</summary>
        public void Activate()
        {
        }

        /// <summary>The tab left the screen.</summary>
        public void Deactivate()
        {
        }
    }
}
```

**Code 2.2 - new file** `Nova.ViewModels/Pages/Training/TrainingSetupViewModel.cs`

```csharp
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nova.Abstractions.Services;
using Nova.ViewModels.Common;

namespace Nova.ViewModels.Pages.Training
{
    /// <summary>The Training page's Setup tab: values the operator sends to the PLC.</summary>
    public sealed partial class TrainingSetupViewModel : ObservableObject, IActivatableTab
    {
        private readonly IDialogService _dialog;

        public TrainingSetupViewModel(IDialogService dialog)
        {
            _dialog = dialog;
        }

        /// <summary>The tab came on screen.</summary>
        public void Activate()
        {
        }

        /// <summary>The tab left the screen.</summary>
        public void Deactivate()
        {
        }
    }
}
```

**Code 2.3 - change** `Nova.ViewModels/Pages/Training/TrainingViewModel.cs`

```diff
+using System.Collections.ObjectModel;
+using CommunityToolkit.Mvvm.ComponentModel;
 using Nova.Abstractions.Data;
 using Nova.Abstractions.Services;
+using Nova.ViewModels.Common;
 using Nova.ViewModels.Pages.Audio;
 
 namespace Nova.ViewModels.Pages.Training
 {
     /// <summary>The Training page: one main tab of the indicator bar.</summary>
-    public sealed class TrainingViewModel : AudioPageViewModel
+    public sealed partial class TrainingViewModel : AudioPageViewModel, ITabHost
     {
-        public TrainingViewModel(IAppSession session)
+        private bool _isOnScreen;
+
+        [ObservableProperty]
+        private TabItemViewModel _selectedTab;
+
+        public TrainingViewModel(IAppSession session, IDialogService dialog)
             : base(session)
         {
+            Tabs.Add(new TabItemViewModel("Monitor", "Activity", new TrainingMonitorViewModel(dialog)));
+            Tabs.Add(new TabItemViewModel("Setup", "Settings2", new TrainingSetupViewModel(dialog)));
+            SelectedTab = Tabs[0];
         }
 
         public override AppPageNames PageName => AppPageNames.Training;
 
         public string Heading => "Training page";
+
+        public ObservableCollection<TabItemViewModel> Tabs { get; } = new ObservableCollection<TabItemViewModel>();
+
+        partial void OnSelectedTabChanged(TabItemViewModel oldValue, TabItemViewModel newValue)
+        {
+            if (!_isOnScreen)
+                return;
+
+            oldValue?.Deactivate();
+            newValue?.Activate();
+        }
+
+        public override void OnNavigatedTo()
+        {
+            base.OnNavigatedTo();
+            _isOnScreen = true;
+            SelectedTab?.Activate();
+        }
+
+        public override void OnNavigatedFrom()
+        {
+            _isOnScreen = false;
+            SelectedTab?.Deactivate();
+            base.OnNavigatedFrom();
+        }
     }
 }
```

**Code 2.4 - new file** `Nova.Wpf.App/Views/Pages/Training/TrainingMonitorView.xaml`

```xml
<UserControl x:Class="Nova.Wpf.App.Views.Pages.Training.TrainingMonitorView"
             xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
             Background="Transparent">
    <StackPanel Margin="16">
        <TextBlock Style="{StaticResource Audio.Title3}" Text="Monitor"/>
    </StackPanel>
</UserControl>
```

**Code 2.5 - new file** `Nova.Wpf.App/Views/Pages/Training/TrainingMonitorView.xaml.cs`

```csharp
using System.Windows.Controls;

namespace Nova.Wpf.App.Views.Pages.Training
{
    public partial class TrainingMonitorView : UserControl
    {
        public TrainingMonitorView()
        {
            InitializeComponent();
        }
    }
}
```

**Code 2.6 - new file** `Nova.Wpf.App/Views/Pages/Training/TrainingSetupView.xaml`

```xml
<UserControl x:Class="Nova.Wpf.App.Views.Pages.Training.TrainingSetupView"
             xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
             xmlns:behaviors="clr-namespace:Nova.Wpf.UI.Behaviors;assembly=Nova.Wpf.UI"
             Background="Transparent">
    <StackPanel Margin="16">
        <TextBlock Style="{StaticResource Audio.Title3}" Text="Setup"/>
    </StackPanel>
</UserControl>
```

**Code 2.7 - new file** `Nova.Wpf.App/Views/Pages/Training/TrainingSetupView.xaml.cs`

```csharp
using System.Windows.Controls;

namespace Nova.Wpf.App.Views.Pages.Training
{
    public partial class TrainingSetupView : UserControl
    {
        public TrainingSetupView()
        {
            InitializeComponent();
        }
    }
}
```

**Code 2.8 - change** `Nova.Wpf.App/Views/Pages/Training/TrainingView.xaml`

```diff
         </Grid.RowDefinitions>
 
         <TextBlock Grid.Row="0" Style="{StaticResource Audio.Title2}" Text="{Binding Heading, Mode=OneWay}" Margin="0,0,0,12"/>
+
+        <TabControl Grid.Row="1" ItemsSource="{Binding Tabs}" SelectedItem="{Binding SelectedTab}">
+            <TabControl.Resources>
+                <DataTemplate DataType="{x:Type trainingVm:TrainingMonitorViewModel}">
+                    <local:TrainingMonitorView/>
+                </DataTemplate>
+                <DataTemplate DataType="{x:Type trainingVm:TrainingSetupViewModel}">
+                    <local:TrainingSetupView/>
+                </DataTemplate>
+            </TabControl.Resources>
+        </TabControl>
     </Grid>
 </UserControl>
```

**Explanation.** `OnSelectedTabChanged(old, new)` is written by the toolkit and runs at each selection. The old tab is deactivated, the new one activated. `_isOnScreen` makes sure that nothing is activated while another page is shown.

**Expected result.** Two tabs. Each shows its heading.

**Testing.** Breakpoints in both `Activate()` and `Deactivate()`. Each change calls one of each. Leaving the page calls `Deactivate()`.

**Common errors.** `partial` missing: "OnSelectedTabChanged has no defining declaration". The tab shows a class name: template missing in `TabControl.Resources`.

**Troubleshooting.** Is `TabControl.ItemsSource` bound to `Tabs`? Look for binding errors in the Output window.

---

### Exercise 3 - Add a button

**Objective.** A Test button counts its clicks. No PLC.

**Prerequisites.** Exercise 2.

**Files to inspect.** Section 13.2; any view with `Audio.Button`.

**Steps**

1. Add the command, the property `Clicks` and the method to the ViewModel.
2. Add the button and the text to the view.

**Files to create** (none)

**Files to modify** (2): `Nova.ViewModels/Pages/Training/TrainingMonitorViewModel.cs`, `Nova.Wpf.App/Views/Pages/Training/TrainingMonitorView.xaml`

**Code 3.1 - change** `Nova.ViewModels/Pages/Training/TrainingMonitorViewModel.cs`

```diff
         public TrainingMonitorViewModel(IDialogService dialog)
         {
             _dialog = dialog;
+            TestCommand = new RelayCommand(Test);
+        }
+
+        // ---- Exercise 3: a button ----------------------------------------------------------
+
+        public IRelayCommand TestCommand { get; }
+
+        [ObservableProperty]
+        private int _clicks;
+
+        private void Test()
+        {
+            Clicks++;
         }
 
         /// <summary>The tab came on screen.</summary>
```

**Code 3.2 - change** `Nova.Wpf.App/Views/Pages/Training/TrainingMonitorView.xaml`

```diff
              Background="Transparent">
     <StackPanel Margin="16">
         <TextBlock Style="{StaticResource Audio.Title3}" Text="Monitor"/>
+
+        <StackPanel Orientation="Horizontal" Margin="0,12,0,0">
+            <Button Style="{StaticResource Audio.Button}" Width="160" Content="Test" Command="{Binding TestCommand}"/>
+            <TextBlock Style="{StaticResource Audio.Body}" VerticalAlignment="Center" Margin="12,0,0,0"
+                       Text="{Binding Clicks, StringFormat='Clicked {0} times'}"/>
+        </StackPanel>
     </StackPanel>
 </UserControl>
```

**Explanation.** `RelayCommand` calls `Test()`. `Clicks++` writes the property, so the text changes by itself.

**Expected result.** "Clicked 1 times", "Clicked 2 times", ...

**Testing.** Click five times. Leave the page and return: the number is kept.

**Common errors.** `_clicks++` instead of `Clicks++`: the screen stays at 0.

**Troubleshooting.** Output window: "TestCommand property not found" means that the name or the `DataContext` is wrong.

---

### Exercise 4 - Connect a button to a backend method

**Objective.** A Start button asks, calls a service, and shows success or failure. The service only writes a log line for now.

**Prerequisites.** Exercise 3. Section 15.

**Files to inspect.** `IHomingService.cs`, `TwincatHomingService.cs`, `ManualTabViewModel.cs`.

**Steps**

1. Create the interface `ITrainingService`.
2. Create the service.
3. Register it in `App.xaml.cs`, before the homing service.
4. Pass it through `TrainingViewModel` to the two child ViewModels.
5. Add `StartCommand` and the button.

**Files to create** (2): `Nova.Abstractions/Services/Plc/ITrainingService.cs`, `Nova.Wpf.App/Services/Twincat/Training/TwincatTrainingService.cs`

**Files to modify** (5): `Nova.ViewModels/Pages/Training/TrainingMonitorViewModel.cs`, `Nova.ViewModels/Pages/Training/TrainingSetupViewModel.cs`, `Nova.ViewModels/Pages/Training/TrainingViewModel.cs`, `Nova.Wpf.App/App.xaml.cs`, `Nova.Wpf.App/Views/Pages/Training/TrainingMonitorView.xaml`

**Code 4.1 - new file** `Nova.Abstractions/Services/Plc/ITrainingService.cs`

```csharp
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Nova.Abstractions.Services
{
    /// <summary>What the Training page needs from the machine. No TwinCAT type appears here.</summary>
    public interface ITrainingService
    {
        /// <summary>Sends the start request.</summary>
        Task StartAsync();
    }
}
```

**Code 4.2 - new file** `Nova.Wpf.App/Services/Twincat/Training/TwincatTrainingService.cs`

```csharp
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Nova.Abstractions.Services;
using Nova.Alarm;
using Nova.Wpf.App.Services.Twincat.Mapping;
using Teal.Library.Log;

namespace Nova.Wpf.App.Services.Twincat
{
    /// <summary>The Training page's values and commands, over the TwinCAT variables of the symbol map.</summary>
    public sealed class TwincatTrainingService : ITrainingService
    {
        public Task StartAsync()
        {
            Logger.WriteLog(LogType.Info, "Training", "Training", "Start requested.", string.Empty);
            return Task.CompletedTask;
        }
    }
}
```

**Code 4.3 - change** `Nova.ViewModels/Pages/Training/TrainingMonitorViewModel.cs`

```diff
     public sealed partial class TrainingMonitorViewModel : ObservableObject, IActivatableTab
     {
         private readonly IDialogService _dialog;
+        private readonly ITrainingService _training;
 
-        public TrainingMonitorViewModel(IDialogService dialog)
+        public TrainingMonitorViewModel(IDialogService dialog, ITrainingService training)
         {
             _dialog = dialog;
+            _training = training;
             TestCommand = new RelayCommand(Test);
+            StartCommand = new AsyncRelayCommand(StartAsync, () => CanStart);
         }
 
         // ---- Exercise 3: a button ----------------------------------------------------------
   ...
             Clicks++;
         }
 
+        // ---- Exercise 4: a button that calls the backend -----------------------------------
+
+        public IAsyncRelayCommand StartCommand { get; }
+
+        private bool CanStart => _training != null;
+
+        [ObservableProperty]
+        private string _message = string.Empty;
+
+        private async Task StartAsync()
+        {
+            if (!_dialog.Confirm("Send the start request to the PLC?", "Training"))
+                return;
+
+            try
+            {
+                await _training.StartAsync();
+                Message = "Start request sent at " + DateTime.Now.ToString("HH:mm:ss") + ".";
+            }
+            catch (Exception ex)
+            {
+                Message = "Start request failed.";
+                _dialog.ShowError("The start request could not be sent: " + ex.Message, "Training");
+            }
+        }
+
         /// <summary>The tab came on screen.</summary>
         public void Activate()
         {
```

**Code 4.4 - change** `Nova.ViewModels/Pages/Training/TrainingSetupViewModel.cs`

```diff
     public sealed partial class TrainingSetupViewModel : ObservableObject, IActivatableTab
     {
         private readonly IDialogService _dialog;
+        private readonly ITrainingService _training;
 
-        public TrainingSetupViewModel(IDialogService dialog)
+        public TrainingSetupViewModel(IDialogService dialog, ITrainingService training)
         {
             _dialog = dialog;
+            _training = training;
         }
 
         /// <summary>The tab came on screen.</summary>
```

**Code 4.5 - change** `Nova.ViewModels/Pages/Training/TrainingViewModel.cs`

```diff
         [ObservableProperty]
         private TabItemViewModel _selectedTab;
 
-        public TrainingViewModel(IAppSession session, IDialogService dialog)
+        public TrainingViewModel(IAppSession session, IDialogService dialog, ITrainingService training)
             : base(session)
         {
-            Tabs.Add(new TabItemViewModel("Monitor", "Activity", new TrainingMonitorViewModel(dialog)));
-            Tabs.Add(new TabItemViewModel("Setup", "Settings2", new TrainingSetupViewModel(dialog)));
+            Tabs.Add(new TabItemViewModel("Monitor", "Activity", new TrainingMonitorViewModel(dialog, training)));
+            Tabs.Add(new TabItemViewModel("Setup", "Settings2", new TrainingSetupViewModel(dialog, training)));
             SelectedTab = Tabs[0];
         }
 
```

**Code 4.6 - change** `Nova.Wpf.App/Views/Pages/Training/TrainingMonitorView.xaml`

```diff
             <TextBlock Style="{StaticResource Audio.Body}" VerticalAlignment="Center" Margin="12,0,0,0"
                        Text="{Binding Clicks, StringFormat='Clicked {0} times'}"/>
         </StackPanel>
+
+        <StackPanel Orientation="Horizontal" Margin="0,12,0,0">
+            <Button Style="{StaticResource Audio.FilledButton}" Width="160" Content="Start" Command="{Binding StartCommand}"/>
+            <TextBlock Style="{StaticResource Audio.Body}" VerticalAlignment="Center" Margin="12,0,0,0"
+                       Text="{Binding Message}"/>
+        </StackPanel>
     </StackPanel>
 </UserControl>
```

**Code 4.7 - change** `Nova.Wpf.App/App.xaml.cs`

```diff
 
             // The Home page's Homing button: sets the PLC's home command bit TRUE and
             // waits for the PLC's homing-done bit. The PLC owns the homing sequence.
+            services.AddSingleton<ITrainingService, TwincatTrainingService>();
             services.AddSingleton<IHomingService>(new TwincatHomingService(
                 plc,
                 subscriptions,
```

**Explanation.** The ViewModel knows only the interface. The container sees that `TrainingViewModel` wants an `ITrainingService` and passes the registered one.

**Expected result.** Question, then "Start request sent at ...". The `MachineLog` has the line "Start requested."

**Testing.** Answer No: nothing changes. Then put `throw new InvalidOperationException("test");` into `StartAsync` of the service: an error window appears. Remove it again.

**Common errors.** Service not registered: exception when the page opens.

**Troubleshooting.** Breakpoints in the ViewModel's and in the service's `StartAsync`.

---

### Exercise 5 - Add a new TwinCAT BOOL variable

**Objective.** Start pulses `GVL_Training.bStart` in the PLC.

**Prerequisites.** Exercise 4, the PLC variables of 33.0. Sections 19 and 21.

**Files to inspect.** `PlcSymbols.json`, `PlcSymbolMap.cs`, `TwincatMachineOrchestrator.cs` (method `Pulse`).

**Steps**

1. Add the section `Training` to `PlcSymbols.json`, **in both files**.
2. Add the class `TrainingSymbols`, the property, the `Normalised()` line and the `NamedSymbols()` line.
3. Give the service the connection and the names. Write the pulse.
4. Change the registration.

**Files to create** (none)

**Files to modify** (4): `Nova.Wpf.App/App.xaml.cs`, `Nova.Wpf.App/Data/PlcSymbols.json`, `Nova.Wpf.App/Services/Twincat/Mapping/PlcSymbolMap.cs`, `Nova.Wpf.App/Services/Twincat/Training/TwincatTrainingService.cs`

**Code 5.1 - change** `Nova.Wpf.App/Data/PlcSymbols.json`

```diff
   // The BOOL that disables a non-critical sensor, by the sensor's Id in
   // Data\Settings\Sensors.json:   "CC1-1": "GVL_HMI.bDisable_CC1_UC_Ent"
   // PLC TODO: the PLC has no per-sensor disable bits yet.
+  // The Training page (example of the UI SOP). These variables must exist in the PLC project.
+  "Training": {
+    "Start": "GVL_Training.bStart", // BOOL, pulsed 200 ms
+  },
+
   "SensorDisable": {
   }
 }
```

**Code 5.2 - change** `Nova.Wpf.App/Services/Twincat/Mapping/PlcSymbolMap.cs`

```diff
         /// </summary>
         public SensorDisableSymbols SensorDisable { get; set; } = new SensorDisableSymbols();
 
+        /// <summary>The Training page.</summary>
+        public TrainingSymbols Training { get; set; } = new TrainingSymbols();
+
         /// <summary>
         /// Reads the map. A missing or unreadable file gives an empty map - every function
         /// then reports itself as not wired - and says so in <paramref name="warnings"/>.
   ...
             Parameters = new Dictionary<string, ParameterSymbol>(
                 Parameters ?? new Dictionary<string, ParameterSymbol>(), StringComparer.OrdinalIgnoreCase);
             SensorDisable = SensorDisable ?? new SensorDisableSymbols();
+            Training = Training ?? new TrainingSymbols();
             return this;
         }
 
   ...
             foreach (var parameter in Parameters)
                 add("Parameters." + parameter.Key, parameter.Value == null ? null : parameter.Value.Symbol);
             add("SensorDisable.Array", SensorDisable.Array);
+            add("Training.Start", Training.Start);
 
             return symbols;
         }
   ...
         public int FirstIndex { get; set; }
     }
 
+    /// <summary>The Training page's PLC variables.</summary>
+    public sealed class TrainingSymbols
+    {
+        /// <summary>BOOL, pulsed.</summary>
+        public string Start { get; set; } = string.Empty;
+    }
+
     public sealed class CommandSymbols
     {
         /// <summary>START push button, pulsed. Also resumes from pause.</summary>
```

**Code 5.3 - change** `Nova.Wpf.App/Services/Twincat/Training/TwincatTrainingService.cs`

```diff
     /// <summary>The Training page's values and commands, over the TwinCAT variables of the symbol map.</summary>
     public sealed class TwincatTrainingService : ITrainingService
     {
+        private readonly TwincatPlcConnection _plc;
+        private readonly TrainingSymbols _names;
+
+        public TwincatTrainingService(TwincatPlcConnection plc, TrainingSymbols names)
+        {
+            _plc = plc ?? throw new ArgumentNullException(nameof(plc));
+            _names = names ?? new TrainingSymbols();
+        }
+
         public Task StartAsync()
         {
-            Logger.WriteLog(LogType.Info, "Training", "Training", "Start requested.", string.Empty);
-            return Task.CompletedTask;
+            return Task.Run(() =>
+            {
+                string symbol = Require(_names.Start, "Start");
+                _plc.WriteSymbol(symbol, true);
+                try
+                {
+                    Thread.Sleep(200);
+                }
+                finally
+                {
+                    _plc.WriteSymbol(symbol, false);
+                }
+
+                Logger.WriteLog(LogType.Info, "PLC", "Training", "Start pressed.", string.Empty);
+            });
+        }
+
+        /// <summary>The mapped name, or an error that says what is missing. Also refuses while the PLC is away.</summary>
+        private string Require(string symbol, string entry)
+        {
+            if (!PlcSymbolMap.Has(symbol))
+                throw new InvalidOperationException("Training." + entry + " is blank in Data\\" + PlcSymbolMap.FileName + ".");
+            if (!_plc.IsConnected)
+                throw new InvalidOperationException("the PLC at " + _plc.Address + " is not reachable or not in Run");
+
+            return symbol.Trim();
         }
     }
 }
```

**Code 5.4 - change** `Nova.Wpf.App/App.xaml.cs`

```diff
 
             // The Home page's Homing button: sets the PLC's home command bit TRUE and
             // waits for the PLC's homing-done bit. The PLC owns the homing sequence.
-            services.AddSingleton<ITrainingService, TwincatTrainingService>();
+            services.AddSingleton<ITrainingService>(sp => new TwincatTrainingService(plc, plcMap.Training));
             services.AddSingleton<IHomingService>(new TwincatHomingService(
                 plc,
                 subscriptions,
```

**Explanation.** `Require` turns two typical problems into clear texts: blank name, PLC not there. `finally` guarantees the FALSE.

**Expected result.** `bStart` is TRUE for 200 ms in the online view of XAE.

**Testing.** (a) PLC in Run: a counter on `R_TRIG(bStart)` in your PLC goes up by one per click. (b) PLC stopped: "The start request could not be sent: the PLC at ... is not reachable or not in Run". (c) Name blank: "Training.Start is blank in Data\PlcSymbols.json."

**Common errors.** (c) although you typed the name: data folder. The online view may miss a 200 ms pulse; use the counter.

**Troubleshooting.** The start warning "... do not exist in the PLC" names a wrong spelling.

---

### Exercise 6 - Read a TwinCAT variable and display it

**Objective.** A button reads the temperature once.

**Prerequisites.** Exercise 5. Section 20.

**Files to inspect.** `TwincatPlcConnection.ReadSymbol`, `PlcValues.cs`.

**Steps:** 1. Map `Temperature`. 2. Interface and service method. 3. Command and text. 4. Button and label.

**Files to create** (none)

**Files to modify** (6): `Nova.Abstractions/Services/Plc/ITrainingService.cs`, `Nova.ViewModels/Pages/Training/TrainingMonitorViewModel.cs`, `Nova.Wpf.App/Data/PlcSymbols.json`, `Nova.Wpf.App/Services/Twincat/Mapping/PlcSymbolMap.cs`, `Nova.Wpf.App/Services/Twincat/Training/TwincatTrainingService.cs`, `Nova.Wpf.App/Views/Pages/Training/TrainingMonitorView.xaml`

**Code 6.1 - change** `Nova.Abstractions/Services/Plc/ITrainingService.cs`

```diff
     {
         /// <summary>Sends the start request.</summary>
         Task StartAsync();
+
+        /// <summary>Reads the temperature once.</summary>
+        Task<double> ReadTemperatureAsync();
     }
 }
```

**Code 6.2 - change** `Nova.Wpf.App/Data/PlcSymbols.json`

```diff
   // The Training page (example of the UI SOP). These variables must exist in the PLC project.
   "Training": {
     "Start": "GVL_Training.bStart", // BOOL, pulsed 200 ms
+    "Temperature": "GVL_Training.fTemperature", // REAL, degC
   },
 
   "SensorDisable": {
```

**Code 6.3 - change** `Nova.Wpf.App/Services/Twincat/Mapping/PlcSymbolMap.cs`

```diff
                 add("Parameters." + parameter.Key, parameter.Value == null ? null : parameter.Value.Symbol);
             add("SensorDisable.Array", SensorDisable.Array);
             add("Training.Start", Training.Start);
+            add("Training.Temperature", Training.Temperature);
 
             return symbols;
         }
   ...
     {
         /// <summary>BOOL, pulsed.</summary>
         public string Start { get; set; } = string.Empty;
+
+        /// <summary>REAL, °C.</summary>
+        public string Temperature { get; set; } = string.Empty;
     }
 
     public sealed class CommandSymbols
```

**Code 6.4 - change** `Nova.Wpf.App/Services/Twincat/Training/TwincatTrainingService.cs`

```diff
 
             return symbol.Trim();
         }
+
+        public Task<double> ReadTemperatureAsync()
+        {
+            return Task.Run(() =>
+                Convert.ToDouble(_plc.ReadSymbol(Require(_names.Temperature, "Temperature"))));
+        }
     }
 }
```

**Code 6.5 - change** `Nova.ViewModels/Pages/Training/TrainingMonitorViewModel.cs`

```diff
             _training = training;
             TestCommand = new RelayCommand(Test);
             StartCommand = new AsyncRelayCommand(StartAsync, () => CanStart);
+            ReadTemperatureCommand = new AsyncRelayCommand(ReadTemperatureAsync);
         }
 
         // ---- Exercise 3: a button ----------------------------------------------------------
   ...
             }
         }
 
+        // ---- Exercise 6: read once ---------------------------------------------------------
+
+        public IAsyncRelayCommand ReadTemperatureCommand { get; }
+
+        [ObservableProperty]
+        private string _temperatureText = "-";
+
+        private async Task ReadTemperatureAsync()
+        {
+            try
+            {
+                double value = await _training.ReadTemperatureAsync();
+                TemperatureText = value.ToString("0.0") + " °C";
+            }
+            catch (Exception ex)
+            {
+                TemperatureText = "-";
+                _dialog.ShowError("The temperature could not be read: " + ex.Message, "Training");
+            }
+        }
+
         /// <summary>The tab came on screen.</summary>
         public void Activate()
         {
```

**Code 6.6 - change** `Nova.Wpf.App/Views/Pages/Training/TrainingMonitorView.xaml`

```diff
             <TextBlock Style="{StaticResource Audio.Body}" VerticalAlignment="Center" Margin="12,0,0,0"
                        Text="{Binding Message}"/>
         </StackPanel>
+
+        <StackPanel Orientation="Horizontal" Margin="0,12,0,0">
+            <Button Style="{StaticResource Audio.Button}" Width="160" Content="Read temperature"
+                    Command="{Binding ReadTemperatureCommand}"/>
+            <TextBlock Style="{StaticResource Audio.Headline}" VerticalAlignment="Center" Margin="12,0,0,0"
+                       Text="{Binding TemperatureText}"/>
+        </StackPanel>
     </StackPanel>
 </UserControl>
```

**Explanation.** REAL arrives as `float` in an `object`. `Convert.ToDouble` accepts it; the cast `(double)value` would fail.

**Expected result.** "21.5 °C".

**Testing.** Change `fTemperature` in XAE. The screen changes only after the next click: that is a *read*.

**Common errors.** `InvalidCastException`: direct cast.

**Troubleshooting.** The error window shows the ADS reason. "Symbol not found" is a name problem.

---

### Exercise 7 - Write a value from the UI to TwinCAT

**Objective.** The Setup tab writes a set point from 0 to 80 °C and shows what the PLC holds.

**Prerequisites.** Exercise 6. Section 21.

**Files to inspect.** `StepperControlViewModel.cs` (velocity), `PlcValues.ToPlc`.

**Steps:** 1. Map `SetPoint`. 2. Service: write, read back. 3. ViewModel: parse, range, message. 4. Text box and button.

**Files to create** (none)

**Files to modify** (6): `Nova.Abstractions/Services/Plc/ITrainingService.cs`, `Nova.ViewModels/Pages/Training/TrainingSetupViewModel.cs`, `Nova.Wpf.App/Data/PlcSymbols.json`, `Nova.Wpf.App/Services/Twincat/Mapping/PlcSymbolMap.cs`, `Nova.Wpf.App/Services/Twincat/Training/TwincatTrainingService.cs`, `Nova.Wpf.App/Views/Pages/Training/TrainingSetupView.xaml`

**Code 7.1 - change** `Nova.Abstractions/Services/Plc/ITrainingService.cs`

```diff
 
         /// <summary>Reads the temperature once.</summary>
         Task<double> ReadTemperatureAsync();
+
+        /// <summary>Writes the set point and reads it back.</summary>
+        Task<double> WriteSetPointAsync(double value);
     }
 }
```

**Code 7.2 - change** `Nova.Wpf.App/Data/PlcSymbols.json`

```diff
   "Training": {
     "Start": "GVL_Training.bStart", // BOOL, pulsed 200 ms
     "Temperature": "GVL_Training.fTemperature", // REAL, degC
+    "SetPoint": "GVL_Training.fSetPoint", // REAL, degC
   },
 
   "SensorDisable": {
```

**Code 7.3 - change** `Nova.Wpf.App/Services/Twincat/Mapping/PlcSymbolMap.cs`

```diff
             add("SensorDisable.Array", SensorDisable.Array);
             add("Training.Start", Training.Start);
             add("Training.Temperature", Training.Temperature);
+            add("Training.SetPoint", Training.SetPoint);
 
             return symbols;
         }
   ...
 
         /// <summary>REAL, °C.</summary>
         public string Temperature { get; set; } = string.Empty;
+
+        /// <summary>REAL, °C, written by the HMI.</summary>
+        public string SetPoint { get; set; } = string.Empty;
     }
 
     public sealed class CommandSymbols
```

**Code 7.4 - change** `Nova.Wpf.App/Services/Twincat/Training/TwincatTrainingService.cs`

```diff
             return Task.Run(() =>
                 Convert.ToDouble(_plc.ReadSymbol(Require(_names.Temperature, "Temperature"))));
         }
+
+        public Task<double> WriteSetPointAsync(double value)
+        {
+            return Task.Run(() =>
+            {
+                string symbol = Require(_names.SetPoint, "SetPoint");
+                _plc.WriteSymbol(symbol, (float)value);           // the PLC variable is REAL, so write a float
+                return Convert.ToDouble(_plc.ReadSymbol(symbol)); // what the PLC really holds now
+            });
+        }
     }
 }
```

**Code 7.5 - change** `Nova.ViewModels/Pages/Training/TrainingSetupViewModel.cs`

```diff
         {
             _dialog = dialog;
             _training = training;
+            WriteSetPointCommand = new AsyncRelayCommand(WriteSetPointAsync);
+        }
+
+        // ---- Exercise 7: write a value -----------------------------------------------------
+
+        private const double MinSetPoint = 0;
+        private const double MaxSetPoint = 80;
+
+        public IAsyncRelayCommand WriteSetPointCommand { get; }
+
+        [ObservableProperty]
+        private string _setPointText = string.Empty;
+
+        [ObservableProperty]
+        private string _setPointResult = string.Empty;
+
+        private async Task WriteSetPointAsync()
+        {
+            double value;
+            if (!double.TryParse((SetPointText ?? string.Empty).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
+                || !(value >= MinSetPoint && value <= MaxSetPoint))
+            {
+                _dialog.ShowWarning("Enter a number from " + MinSetPoint + " to " + MaxSetPoint + ".", "Training");
+                return;
+            }
+
+            try
+            {
+                double inPlc = await _training.WriteSetPointAsync(value);
+                SetPointResult = "The PLC now holds " + inPlc.ToString("0.0", CultureInfo.InvariantCulture) + " °C";
+            }
+            catch (Exception ex)
+            {
+                SetPointResult = "Not written.";
+                _dialog.ShowError("The set point could not be written: " + ex.Message, "Training");
+            }
         }
 
         /// <summary>The tab came on screen.</summary>
```

**Code 7.6 - change** `Nova.Wpf.App/Views/Pages/Training/TrainingSetupView.xaml`

```diff
              Background="Transparent">
     <StackPanel Margin="16">
         <TextBlock Style="{StaticResource Audio.Title3}" Text="Setup"/>
+
+        <StackPanel Orientation="Horizontal" Margin="0,12,0,0">
+            <TextBlock Style="{StaticResource Audio.FieldLabel}" Width="140" VerticalAlignment="Center" Text="Set point (°C)"/>
+            <TextBox Style="{StaticResource Audio.TextBox}" Width="120" behaviors:NumericInput.Mode="Decimal"
+                     Text="{Binding SetPointText, UpdateSourceTrigger=PropertyChanged}"/>
+            <Button Style="{StaticResource Audio.FilledButton}" Width="100" Margin="12,0,0,0" Content="Write"
+                    Command="{Binding WriteSetPointCommand}"/>
+            <TextBlock Style="{StaticResource Audio.Body}" VerticalAlignment="Center" Margin="12,0,0,0"
+                       Text="{Binding SetPointResult}"/>
+        </StackPanel>
     </StackPanel>
 </UserControl>
```

**Explanation.** `CultureInfo.InvariantCulture` accepts `42.5` with a dot on every PC. The test `!(value >= Min && value <= Max)` also refuses `NaN`. `(float)` matches REAL.

**Expected result.** "The PLC now holds 42.5 °C".

**Testing.** `42.5` works. `200`, `abc`, an empty box and `NaN` are refused: "Enter a number from 0 to 80."

**Common errors.** Value written without `(float)`.

**Troubleshooting.** If the read-back differs from your value, the PLC program writes the variable too.

---

### Exercise 8 - Subscribe to a TwinCAT variable

**Objective.** The service follows `nCount` and reports changes. Nothing new is visible yet.

**Prerequisites.** Exercise 7. Sections 22 and 23.

**Files to inspect.** `PlcSubscriptions.cs`, `StaticDynamicView.xaml.cs`.

**Steps:** 1. Map `Count`. 2. `TrainingStatus`, `Changed`, `Follow`, `Read` in the interface. 3. Service: list, handlers. 4. ViewModel: `Activate`, `Deactivate`, `Refresh`. 5. Registration with `subscriptions`.

**Files to create** (none)

**Files to modify** (6): `Nova.Abstractions/Services/Plc/ITrainingService.cs`, `Nova.ViewModels/Pages/Training/TrainingMonitorViewModel.cs`, `Nova.Wpf.App/App.xaml.cs`, `Nova.Wpf.App/Data/PlcSymbols.json`, `Nova.Wpf.App/Services/Twincat/Mapping/PlcSymbolMap.cs`, `Nova.Wpf.App/Services/Twincat/Training/TwincatTrainingService.cs`

**Code 8.1 - change** `Nova.Abstractions/Services/Plc/ITrainingService.cs`

```diff
 
         /// <summary>Writes the set point and reads it back.</summary>
         Task<double> WriteSetPointAsync(double value);
+
+        /// <summary>Raised when a value or the PLC connection changed. Comes on a background thread.</summary>
+        event EventHandler Changed;
+
+        /// <summary>Subscribes the live values until the returned handle is disposed.</summary>
+        IDisposable Follow();
+
+        /// <summary>The values the PLC last pushed. Does not talk to the PLC.</summary>
+        TrainingStatus Read();
+    }
+
+    /// <summary>One picture of the live values.</summary>
+    public sealed class TrainingStatus
+    {
+        public bool IsLive { get; set; }
+
+        public int Count { get; set; }
     }
 }
```

**Code 8.2 - change** `Nova.Wpf.App/Data/PlcSymbols.json`

```diff
     "Start": "GVL_Training.bStart", // BOOL, pulsed 200 ms
     "Temperature": "GVL_Training.fTemperature", // REAL, degC
     "SetPoint": "GVL_Training.fSetPoint", // REAL, degC
+    "Count": "GVL_Training.nCount", // DINT
   },
 
   "SensorDisable": {
```

**Code 8.3 - change** `Nova.Wpf.App/Services/Twincat/Mapping/PlcSymbolMap.cs`

```diff
             add("Training.Start", Training.Start);
             add("Training.Temperature", Training.Temperature);
             add("Training.SetPoint", Training.SetPoint);
+            add("Training.Count", Training.Count);
 
             return symbols;
         }
   ...
 
         /// <summary>REAL, °C, written by the HMI.</summary>
         public string SetPoint { get; set; } = string.Empty;
+
+        /// <summary>DINT.</summary>
+        public string Count { get; set; } = string.Empty;
     }
 
     public sealed class CommandSymbols
```

**Code 8.4 - change** `Nova.Wpf.App/Services/Twincat/Training/TwincatTrainingService.cs`

```diff
     {
         private readonly TwincatPlcConnection _plc;
         private readonly TrainingSymbols _names;
+        private readonly PlcSubscriptions _subscriptions;
 
-        public TwincatTrainingService(TwincatPlcConnection plc, TrainingSymbols names)
+        public event EventHandler Changed;
+
+        public TwincatTrainingService(TwincatPlcConnection plc, PlcSubscriptions subscriptions, TrainingSymbols names)
         {
             _plc = plc ?? throw new ArgumentNullException(nameof(plc));
+            _subscriptions = subscriptions ?? throw new ArgumentNullException(nameof(subscriptions));
             _names = names ?? new TrainingSymbols();
+
+            _subscriptions.ValueChanged += OnValueChanged;
+            _subscriptions.LiveChanged += OnLiveChanged;
         }
 
         public Task StartAsync()
   ...
                 return Convert.ToDouble(_plc.ReadSymbol(symbol)); // what the PLC really holds now
             });
         }
+
+        /// <summary>Name and C# type of every live value. The type must be the exact match of the PLC type.</summary>
+        private List<KeyValuePair<string, Type>> LiveSymbols()
+        {
+            var symbols = new List<KeyValuePair<string, Type>>();
+            Action<string, Type> add = (symbol, type) =>
+            {
+                if (PlcSymbolMap.Has(symbol))
+                    symbols.Add(new KeyValuePair<string, Type>(symbol.Trim(), type));
+            };
+
+            add(_names.Count, typeof(int));        // DINT
+            return symbols;
+        }
+
+        public IDisposable Follow()
+        {
+            return _subscriptions.Follow(LiveSymbols());
+        }
+
+        public TrainingStatus Read()
+        {
+            var status = new TrainingStatus { IsLive = _subscriptions.IsLive };
+            if (!status.IsLive)
+                return status;
+
+            status.Count = _subscriptions.Get<int>(PlcSymbolMap.Of(_names.Count));
+            return status;
+        }
+
+        // ADS thread: no PLC call, no lock, no UI here. Only pass the news on.
+        private void OnValueChanged(object sender, string symbol)
+        {
+            foreach (KeyValuePair<string, Type> mine in LiveSymbols())
+            {
+                if (string.Equals(mine.Key, symbol, StringComparison.OrdinalIgnoreCase))
+                {
+                    Changed?.Invoke(this, EventArgs.Empty);
+                    return;
+                }
+            }
+        }
+
+        private void OnLiveChanged(object sender, EventArgs e)
+        {
+            Changed?.Invoke(this, EventArgs.Empty);
+        }
     }
 }
```

**Code 8.5 - change** `Nova.ViewModels/Pages/Training/TrainingMonitorViewModel.cs`

```diff
     {
         private readonly IDialogService _dialog;
         private readonly ITrainingService _training;
+        private readonly SynchronizationContext _ui = SynchronizationContext.Current; // the UI thread
+        private IDisposable _following;                                               // not null while on screen
 
         public TrainingMonitorViewModel(IDialogService dialog, ITrainingService training)
         {
   ...
         /// <summary>The tab came on screen.</summary>
         public void Activate()
         {
+            if (_training == null || _following != null)
+                return;
+
+            _training.Changed += OnTrainingChanged;
+            _following = _training.Follow();
+            Refresh();
         }
 
         /// <summary>The tab left the screen.</summary>
         public void Deactivate()
         {
+            if (_following == null)
+                return;
+
+            _training.Changed -= OnTrainingChanged;
+            _following.Dispose();
+            _following = null;
+        }
+
+        // Background thread: hand over to the UI thread before touching any property.
+        private void OnTrainingChanged(object sender, EventArgs e)
+        {
+            if (_ui == null)
+                Refresh();
+            else
+                _ui.Post(_ => Refresh(), null);
+        }
+
+        private void Refresh()
+        {
+            if (_following == null)
+                return; // the tab was left while this call was on its way
+
+            TrainingStatus status = _training.Read();
         }
     }
 }
```

**Code 8.6 - change** `Nova.Wpf.App/App.xaml.cs`

```diff
 
             // The Home page's Homing button: sets the PLC's home command bit TRUE and
             // waits for the PLC's homing-done bit. The PLC owns the homing sequence.
-            services.AddSingleton<ITrainingService>(sp => new TwincatTrainingService(plc, plcMap.Training));
+            services.AddSingleton<ITrainingService>(sp => new TwincatTrainingService(plc, subscriptions, plcMap.Training));
             services.AddSingleton<IHomingService>(new TwincatHomingService(
                 plc,
                 subscriptions,
```

**Explanation.** `_ui` is stored when the ViewModel is created, on the UI thread. `Post` moves `Refresh` there. `_following` tells whether the tab is on screen, and is the ticket to release.

**Expected result.** The page looks as before. The breakpoint in `Refresh` is hit when you change `nCount` in XAE.

**Testing.** Change `nCount` with the tab open: `Refresh` runs. With the Home page open: it does not.

**Common errors.** `typeof(short)` for a DINT; `Follow()` without keeping the result.

**Troubleshooting.** Error log: "PLC / Subscriptions" names a symbol that could not be subscribed.

---

### Exercise 9 - Display a subscribed value in a label

**Objective.** "Part count" follows the PLC by itself.

**Prerequisites.** Exercise 8.

**Files to inspect.** `TrainingMonitorViewModel.Refresh`.

**Steps:** 1. Property `CountText`. 2. One line in `Refresh`. 3. Label.

**Files to create** (none)

**Files to modify** (2): `Nova.ViewModels/Pages/Training/TrainingMonitorViewModel.cs`, `Nova.Wpf.App/Views/Pages/Training/TrainingMonitorView.xaml`

**Code 9.1 - change** `Nova.ViewModels/Pages/Training/TrainingMonitorViewModel.cs`

```diff
             }
         }
 
+        // ---- Exercise 9: a subscribed value in a label -------------------------------------
+
+        [ObservableProperty]
+        private string _countText = "-";
+
         /// <summary>The tab came on screen.</summary>
         public void Activate()
         {
   ...
                 return; // the tab was left while this call was on its way
 
             TrainingStatus status = _training.Read();
+            CountText = status.IsLive ? status.Count.ToString() : "-";
         }
     }
 }
```

**Code 9.2 - change** `Nova.Wpf.App/Views/Pages/Training/TrainingMonitorView.xaml`

```diff
             <TextBlock Style="{StaticResource Audio.Headline}" VerticalAlignment="Center" Margin="12,0,0,0"
                        Text="{Binding TemperatureText}"/>
         </StackPanel>
+
+        <StackPanel Orientation="Horizontal" Margin="0,12,0,0">
+            <TextBlock Style="{StaticResource Audio.Body}" Width="160" Text="Part count"/>
+            <TextBlock Style="{StaticResource Audio.Headline}" Margin="12,0,0,0" Text="{Binding CountText}"/>
+        </StackPanel>
     </StackPanel>
 </UserControl>
```

**Explanation.** The dash replaces the number when the PLC is away. An old number would look current.

**Expected result.** The number changes about 0.1 s after the PLC.

**Testing.** Let the PLC count once per second. Stop the PLC: dash. Start it: the number returns.

**Common errors.** The number is always 0: the types in `Follow` and `Get` differ.

**Troubleshooting.** Breakpoint in `Read()`: is `IsLive` true? What does `Get<int>` return?

---

### Exercise 10 - Create a PLC status indicator

**Objective.** A lamp is green while `bLampOn` is TRUE.

**Prerequisites.** Exercise 9.

**Files to inspect.** `StatusIndicator` in `Nova.Wpf.UI`.

**Steps:** 1. Map `LampOn`. 2. Status, service, ViewModel. 3. `Ellipse` with a `DataTrigger`.

**Files to create** (none)

**Files to modify** (6): `Nova.Abstractions/Services/Plc/ITrainingService.cs`, `Nova.ViewModels/Pages/Training/TrainingMonitorViewModel.cs`, `Nova.Wpf.App/Data/PlcSymbols.json`, `Nova.Wpf.App/Services/Twincat/Mapping/PlcSymbolMap.cs`, `Nova.Wpf.App/Services/Twincat/Training/TwincatTrainingService.cs`, `Nova.Wpf.App/Views/Pages/Training/TrainingMonitorView.xaml`

**Code 10.1 - change** `Nova.Abstractions/Services/Plc/ITrainingService.cs`

```diff
         public bool IsLive { get; set; }
 
         public int Count { get; set; }
+
+        public bool LampOn { get; set; }
     }
 }
```

**Code 10.2 - change** `Nova.Wpf.App/Data/PlcSymbols.json`

```diff
     "Temperature": "GVL_Training.fTemperature", // REAL, degC
     "SetPoint": "GVL_Training.fSetPoint", // REAL, degC
     "Count": "GVL_Training.nCount", // DINT
+    "LampOn": "GVL_Training.bLampOn", // BOOL
   },
 
   "SensorDisable": {
```

**Code 10.3 - change** `Nova.Wpf.App/Services/Twincat/Mapping/PlcSymbolMap.cs`

```diff
             add("Training.Temperature", Training.Temperature);
             add("Training.SetPoint", Training.SetPoint);
             add("Training.Count", Training.Count);
+            add("Training.LampOn", Training.LampOn);
 
             return symbols;
         }
   ...
 
         /// <summary>DINT.</summary>
         public string Count { get; set; } = string.Empty;
+
+        /// <summary>BOOL.</summary>
+        public string LampOn { get; set; } = string.Empty;
     }
 
     public sealed class CommandSymbols
```

**Code 10.4 - change** `Nova.Wpf.App/Services/Twincat/Training/TwincatTrainingService.cs`

```diff
             };
 
             add(_names.Count, typeof(int));        // DINT
+            add(_names.LampOn, typeof(bool));      // BOOL
             return symbols;
         }
 
   ...
                 return status;
 
             status.Count = _subscriptions.Get<int>(PlcSymbolMap.Of(_names.Count));
+            status.LampOn = _subscriptions.Get<bool>(PlcSymbolMap.Of(_names.LampOn));
             return status;
         }
 
```

**Code 10.5 - change** `Nova.ViewModels/Pages/Training/TrainingMonitorViewModel.cs`

```diff
         [ObservableProperty]
         private string _countText = "-";
 
+        // ---- Exercise 10: a status indicator -----------------------------------------------
+
+        [ObservableProperty]
+        private bool _isLampOn;
+
         /// <summary>The tab came on screen.</summary>
         public void Activate()
         {
   ...
 
             TrainingStatus status = _training.Read();
             CountText = status.IsLive ? status.Count.ToString() : "-";
+            IsLampOn = status.IsLive && status.LampOn;
         }
     }
 }
```

**Code 10.6 - change** `Nova.Wpf.App/Views/Pages/Training/TrainingMonitorView.xaml`

```diff
             <TextBlock Style="{StaticResource Audio.Body}" Width="160" Text="Part count"/>
             <TextBlock Style="{StaticResource Audio.Headline}" Margin="12,0,0,0" Text="{Binding CountText}"/>
         </StackPanel>
+
+        <StackPanel Orientation="Horizontal" Margin="0,12,0,0">
+            <TextBlock Style="{StaticResource Audio.Body}" Width="160" Text="Lamp"/>
+            <Ellipse Width="16" Height="16" Margin="12,0,0,0">
+                <Ellipse.Style>
+                    <Style TargetType="Ellipse">
+                        <Setter Property="Fill" Value="Gray"/>
+                        <Style.Triggers>
+                            <DataTrigger Binding="{Binding IsLampOn}" Value="True">
+                                <Setter Property="Fill" Value="{DynamicResource Audio.Link.ConnectedBrush}"/>
+                            </DataTrigger>
+                        </Style.Triggers>
+                    </Style>
+                </Ellipse.Style>
+            </Ellipse>
+        </StackPanel>
     </StackPanel>
 </UserControl>
```

**Explanation.** The normal colour must be in a `Setter` of the style, not on the `Ellipse` itself. A value on the control wins over the trigger.

**Expected result.** Green for TRUE, grey for FALSE.

**Testing.** Switch `bLampOn` in XAE.

**Common errors.** `Fill="Gray"` on the `Ellipse`: it never changes.

**Troubleshooting.** Bind a text to `IsLampOn` for a moment. If the text changes, the style is wrong.

---

### Exercise 11 - Create a dropdown connected to PLC data

**Objective.** A mode dropdown that shows `nMode` and writes it.

**Prerequisites.** Exercise 10. Section 26.

**Files to inspect.** section 39.6 (`_isShowingPlcValue`).

**Steps:** 1. Map `Mode`. 2. `WriteModeAsync` in the service. 3. `TrainingMode` with number and name. 4. ViewModel with guard. 5. `ComboBox`.

**Files to create** (none)

**Files to modify** (6): `Nova.Abstractions/Services/Plc/ITrainingService.cs`, `Nova.ViewModels/Pages/Training/TrainingSetupViewModel.cs`, `Nova.Wpf.App/Data/PlcSymbols.json`, `Nova.Wpf.App/Services/Twincat/Mapping/PlcSymbolMap.cs`, `Nova.Wpf.App/Services/Twincat/Training/TwincatTrainingService.cs`, `Nova.Wpf.App/Views/Pages/Training/TrainingSetupView.xaml`

**Code 11.1 - change** `Nova.Abstractions/Services/Plc/ITrainingService.cs`

```diff
 
         /// <summary>The values the PLC last pushed. Does not talk to the PLC.</summary>
         TrainingStatus Read();
+
+        /// <summary>Writes the mode the operator picked.</summary>
+        Task WriteModeAsync(int mode);
     }
 
     /// <summary>One picture of the live values.</summary>
   ...
         public int Count { get; set; }
 
         public bool LampOn { get; set; }
+
+        public int Mode { get; set; }
     }
 }
```

**Code 11.2 - change** `Nova.Wpf.App/Data/PlcSymbols.json`

```diff
     "SetPoint": "GVL_Training.fSetPoint", // REAL, degC
     "Count": "GVL_Training.nCount", // DINT
     "LampOn": "GVL_Training.bLampOn", // BOOL
+    "Mode": "GVL_Training.nMode", // INT: 0 off, 1 slow, 2 fast
   },
 
   "SensorDisable": {
```

**Code 11.3 - change** `Nova.Wpf.App/Services/Twincat/Mapping/PlcSymbolMap.cs`

```diff
             add("Training.SetPoint", Training.SetPoint);
             add("Training.Count", Training.Count);
             add("Training.LampOn", Training.LampOn);
+            add("Training.Mode", Training.Mode);
 
             return symbols;
         }
   ...
 
         /// <summary>BOOL.</summary>
         public string LampOn { get; set; } = string.Empty;
+
+        /// <summary>INT: 0 off, 1 slow, 2 fast. Written and read.</summary>
+        public string Mode { get; set; } = string.Empty;
     }
 
     public sealed class CommandSymbols
```

**Code 11.4 - change** `Nova.Wpf.App/Services/Twincat/Training/TwincatTrainingService.cs`

```diff
 
             add(_names.Count, typeof(int));        // DINT
             add(_names.LampOn, typeof(bool));      // BOOL
+            add(_names.Mode, typeof(short));       // INT
             return symbols;
         }
 
   ...
 
             status.Count = _subscriptions.Get<int>(PlcSymbolMap.Of(_names.Count));
             status.LampOn = _subscriptions.Get<bool>(PlcSymbolMap.Of(_names.LampOn));
+            status.Mode = _subscriptions.Get<short>(PlcSymbolMap.Of(_names.Mode));
             return status;
         }
 
   ...
         {
             Changed?.Invoke(this, EventArgs.Empty);
         }
+
+        public Task WriteModeAsync(int mode)
+        {
+            return Task.Run(() => _plc.WriteSymbol(Require(_names.Mode, "Mode"), (short)mode)); // INT = short
+        }
     }
 }
```

**Code 11.5 - change** `Nova.ViewModels/Pages/Training/TrainingSetupViewModel.cs`

```diff
     {
         private readonly IDialogService _dialog;
         private readonly ITrainingService _training;
+        private readonly SynchronizationContext _ui = SynchronizationContext.Current;
+        private IDisposable _following;
+        private bool _showingPlcValue; // true while the screen copies the PLC's mode: nothing is written back
 
         public TrainingSetupViewModel(IDialogService dialog, ITrainingService training)
         {
   ...
             }
         }
 
+        // ---- Exercise 11: a dropdown both ways ---------------------------------------------
+
+        public IReadOnlyList<TrainingMode> Modes { get; } = new[]
+        {
+            new TrainingMode(0, "Off"),
+            new TrainingMode(1, "Slow"),
+            new TrainingMode(2, "Fast"),
+        };
+
+        [ObservableProperty]
+        private TrainingMode _selectedMode;
+
+        partial void OnSelectedModeChanged(TrainingMode value)
+        {
+            if (_showingPlcValue || value == null || _training == null)
+                return;
+
+            _ = WriteModeAsync(value);
+        }
+
+        private async Task WriteModeAsync(TrainingMode mode)
+        {
+            try
+            {
+                await _training.WriteModeAsync(mode.Value);
+            }
+            catch (Exception ex)
+            {
+                _dialog.ShowError("The mode could not be written: " + ex.Message, "Training");
+                Refresh(); // back to what the PLC has
+            }
+        }
+
+        private void Refresh()
+        {
+            if (_following == null)
+                return;
+
+            TrainingStatus status = _training.Read();
+            _showingPlcValue = true;
+            try
+            {
+                SelectedMode = status.IsLive ? Modes.FirstOrDefault(m => m.Value == status.Mode) : null;
+            }
+            finally
+            {
+                _showingPlcValue = false;
+            }
+        }
+
+        private void OnTrainingChanged(object sender, EventArgs e)
+        {
+            if (_ui == null)
+                Refresh();
+            else
+                _ui.Post(_ => Refresh(), null);
+        }
+
         /// <summary>The tab came on screen.</summary>
         public void Activate()
         {
+            if (_training == null || _following != null)
+                return;
+
+            _training.Changed += OnTrainingChanged;
+            _following = _training.Follow();
+            Refresh();
         }
 
         /// <summary>The tab left the screen.</summary>
         public void Deactivate()
         {
+            if (_following == null)
+                return;
+
+            _training.Changed -= OnTrainingChanged;
+            _following.Dispose();
+            _following = null;
+        }
+    }
+
+    /// <summary>One choice of the dropdown: the number the PLC uses and the words the operator sees.</summary>
+    public sealed class TrainingMode
+    {
+        public TrainingMode(int value, string name)
+        {
+            Value = value;
+            Name = name;
         }
+
+        public int Value { get; }
+
+        public string Name { get; }
     }
 }
```

**Code 11.6 - change** `Nova.Wpf.App/Views/Pages/Training/TrainingSetupView.xaml`

```diff
             <TextBlock Style="{StaticResource Audio.Body}" VerticalAlignment="Center" Margin="12,0,0,0"
                        Text="{Binding SetPointResult}"/>
         </StackPanel>
+
+        <StackPanel Orientation="Horizontal" Margin="0,12,0,0">
+            <TextBlock Style="{StaticResource Audio.FieldLabel}" Width="140" VerticalAlignment="Center" Text="Mode"/>
+            <ComboBox Style="{StaticResource Audio.ComboBox}" Width="160" ItemsSource="{Binding Modes}"
+                      DisplayMemberPath="Name" SelectedItem="{Binding SelectedMode}"/>
+        </StackPanel>
     </StackPanel>
 </UserControl>
```

**Explanation.** `_showingPlcValue` separates "the PLC changed it" from "the operator changed it". After a failed write `Refresh()` puts the old choice back.

**Expected result.** Both directions work.

**Testing.** (a) Choose Fast: `nMode` = 2. (b) Set `nMode` := 1 in XAE: Slow is shown, and nothing is written. (c) Set 7: the dropdown is empty, because no choice has this number. (d) PLC stopped: the dropdown is empty.

**Common errors.** The choice jumps back and forth: guard missing.

**Troubleshooting.** Breakpoint in `WriteModeAsync`. It may be hit only after your own click.

---

### Exercise 12 - Create a table of PLC values

**Objective.** A table shows the three values of `aValues`.

**Prerequisites.** Exercise 11.

**Files to inspect.** `AudioDataView.xaml` (tables), section 19.4 (arrays).

**Steps:** 1. Map the three elements. 2. Service: follow each, collect. 3. Row class and `ShowRows`. 4. `DataGrid`.

**Files to create** (none)

**Files to modify** (6): `Nova.Abstractions/Services/Plc/ITrainingService.cs`, `Nova.ViewModels/Pages/Training/TrainingMonitorViewModel.cs`, `Nova.Wpf.App/Data/PlcSymbols.json`, `Nova.Wpf.App/Services/Twincat/Mapping/PlcSymbolMap.cs`, `Nova.Wpf.App/Services/Twincat/Training/TwincatTrainingService.cs`, `Nova.Wpf.App/Views/Pages/Training/TrainingMonitorView.xaml`

**Code 12.1 - change** `Nova.Abstractions/Services/Plc/ITrainingService.cs`

```diff
         public bool LampOn { get; set; }
 
         public int Mode { get; set; }
+
+        public IReadOnlyList<double> Values { get; set; } = new double[0];
     }
 }
```

**Code 12.2 - change** `Nova.Wpf.App/Data/PlcSymbols.json`

```diff
     "Count": "GVL_Training.nCount", // DINT
     "LampOn": "GVL_Training.bLampOn", // BOOL
     "Mode": "GVL_Training.nMode", // INT: 0 off, 1 slow, 2 fast
+    "Values": [ "GVL_Training.aValues[1]", "GVL_Training.aValues[2]", "GVL_Training.aValues[3]" ], // REAL
   },
 
   "SensorDisable": {
```

**Code 12.3 - change** `Nova.Wpf.App/Services/Twincat/Mapping/PlcSymbolMap.cs`

```diff
             add("Training.Count", Training.Count);
             add("Training.LampOn", Training.LampOn);
             add("Training.Mode", Training.Mode);
+            foreach (string value in Training.Values ?? new List<string>())
+                add("Training.Values", value);
 
             return symbols;
         }
   ...
 
         /// <summary>INT: 0 off, 1 slow, 2 fast. Written and read.</summary>
         public string Mode { get; set; } = string.Empty;
+
+        /// <summary>REAL each, one table row per entry.</summary>
+        public List<string> Values { get; set; } = new List<string>();
     }
 
     public sealed class CommandSymbols
```

**Code 12.4 - change** `Nova.Wpf.App/Services/Twincat/Training/TwincatTrainingService.cs`

```diff
             add(_names.Count, typeof(int));        // DINT
             add(_names.LampOn, typeof(bool));      // BOOL
             add(_names.Mode, typeof(short));       // INT
+            foreach (string value in _names.Values ?? new List<string>())
+                add(value, typeof(float));         // REAL
             return symbols;
         }
 
   ...
             status.Count = _subscriptions.Get<int>(PlcSymbolMap.Of(_names.Count));
             status.LampOn = _subscriptions.Get<bool>(PlcSymbolMap.Of(_names.LampOn));
             status.Mode = _subscriptions.Get<short>(PlcSymbolMap.Of(_names.Mode));
+            var values = new List<double>();
+            foreach (string value in _names.Values ?? new List<string>())
+                values.Add(_subscriptions.Get<float>(PlcSymbolMap.Of(value)));
+            status.Values = values;
             return status;
         }
 
```

**Code 12.5 - change** `Nova.ViewModels/Pages/Training/TrainingMonitorViewModel.cs`

```diff
         [ObservableProperty]
         private bool _isLampOn;
 
+        // ---- Exercise 12: a table ----------------------------------------------------------
+
+        public ObservableCollection<TrainingValueRow> Rows { get; } = new ObservableCollection<TrainingValueRow>();
+
         /// <summary>The tab came on screen.</summary>
         public void Activate()
         {
   ...
             TrainingStatus status = _training.Read();
             CountText = status.IsLive ? status.Count.ToString() : "-";
             IsLampOn = status.IsLive && status.LampOn;
+            ShowRows(status);
         }
+
+        private void ShowRows(TrainingStatus status)
+        {
+            while (Rows.Count < status.Values.Count)
+                Rows.Add(new TrainingValueRow(Rows.Count + 1));
+
+            for (int i = 0; i < Rows.Count; i++)
+                Rows[i].ValueText = i < status.Values.Count ? status.Values[i].ToString("0.000") : "-";
+        }
+    }
+
+    /// <summary>One line of the table.</summary>
+    public sealed partial class TrainingValueRow : ObservableObject
+    {
+        public TrainingValueRow(int number)
+        {
+            Number = number;
+        }
+
+        public int Number { get; }
+
+        [ObservableProperty]
+        private string _valueText = "-";
     }
 }
```

**Code 12.6 - change** `Nova.Wpf.App/Views/Pages/Training/TrainingMonitorView.xaml`

```diff
                 </Ellipse.Style>
             </Ellipse>
         </StackPanel>
+
+        <DataGrid Style="{StaticResource Audio.DataGrid}" Margin="0,16,0,0" MaxHeight="260" Width="360"
+                  HorizontalAlignment="Left" AutoGenerateColumns="False" IsReadOnly="True"
+                  ItemsSource="{Binding Rows}">
+            <DataGrid.Columns>
+                <DataGridTextColumn Header="No." Width="80" Binding="{Binding Number, Mode=OneWay}"/>
+                <DataGridTextColumn Header="Value" Width="*" Binding="{Binding ValueText}"/>
+            </DataGrid.Columns>
+        </DataGrid>
     </StackPanel>
 </UserControl>
```

**Explanation.** The rows are created once and then only their text changes. The table keeps its selection and does not flicker. The three elements come one by one, so a table can be half new for some milliseconds. When values belong together, use one struct.

**Expected result.** Three rows with three decimals.

**Testing.** Change `aValues[2]`: only row 2 changes.

**Common errors.** `GVL_Training.aValues[0]`: the array starts at 1, so the element does not exist.

**Troubleshooting.** The start warning names a missing element.

---

### Exercise 13 - Implement subscription cleanup

**Objective.** The service removes its handlers when the application closes.

**Prerequisites.** Exercise 12. Section 23.4.

**Files to inspect.** `App.RunShutdown`.

**Steps:** 1. Add `IDisposable` and `Dispose()`. 2. Check `Activate` and `Deactivate` once more: each `+=` has its `-=`, each `Follow` its `Dispose`.

**Files to create** (none)

**Files to modify** (1): `Nova.Wpf.App/Services/Twincat/Training/TwincatTrainingService.cs`

**Code 13.1 - change** `Nova.Wpf.App/Services/Twincat/Training/TwincatTrainingService.cs`

```diff
 namespace Nova.Wpf.App.Services.Twincat
 {
     /// <summary>The Training page's values and commands, over the TwinCAT variables of the symbol map.</summary>
-    public sealed class TwincatTrainingService : ITrainingService
+    public sealed class TwincatTrainingService : ITrainingService, IDisposable
     {
         private readonly TwincatPlcConnection _plc;
         private readonly TrainingSymbols _names;
   ...
         {
             return Task.Run(() => _plc.WriteSymbol(Require(_names.Mode, "Mode"), (short)mode)); // INT = short
         }
+
+        /// <summary>Called by the DI container when the application closes.</summary>
+        public void Dispose()
+        {
+            _subscriptions.ValueChanged -= OnValueChanged;
+            _subscriptions.LiveChanged -= OnLiveChanged;
+        }
     }
 }
```

**Explanation.** Two levels of cleaning: the **screen** releases its values on leaving (exercise 8), the **service** detaches at the end. The container calls `Dispose()`, because it created the service through a factory.

**Expected result.** No visible change.

**Testing.** Breakpoint in `Dispose()`: it is hit once when you close. Open and leave the page ten times, then change `nCount` once: `Refresh` runs once.

**Common errors.** `Refresh` runs ten times: `-=` missing in `Deactivate`.

**Troubleshooting.** If `Dispose()` is not hit, check that the registration uses `sp => new ...` and not a ready-made object.

---

### Exercise 14 - Implement connection-loss handling

**Objective.** The page says when the PLC is away, clears its values and locks Start.

**Prerequisites.** Exercise 13. Section 18.4.

**Files to inspect.** `PlcSubscriptions.IsLive`, `NotLiveReason`, `LiveChanged`.

**Steps:** 1. `Reason` in the status. 2. `IsLive` and `ConnectionText`. 3. `CanStart` depends on `IsLive`; `NotifyCanExecuteChanged`. 4. Text in the view.

**Files to create** (none)

**Files to modify** (4): `Nova.Abstractions/Services/Plc/ITrainingService.cs`, `Nova.ViewModels/Pages/Training/TrainingMonitorViewModel.cs`, `Nova.Wpf.App/Services/Twincat/Training/TwincatTrainingService.cs`, `Nova.Wpf.App/Views/Pages/Training/TrainingMonitorView.xaml`

**Code 14.1 - change** `Nova.Abstractions/Services/Plc/ITrainingService.cs`

```diff
         public int Mode { get; set; }
 
         public IReadOnlyList<double> Values { get; set; } = new double[0];
+
+        /// <summary>Why nothing is live, in words for the operator. Empty while live.</summary>
+        public string Reason { get; set; } = string.Empty;
     }
 }
```

**Code 14.2 - change** `Nova.Wpf.App/Services/Twincat/Training/TwincatTrainingService.cs`

```diff
         {
             var status = new TrainingStatus { IsLive = _subscriptions.IsLive };
             if (!status.IsLive)
+            {
+                status.Reason = _subscriptions.NotLiveReason ?? "PLC not connected";
                 return status;
+            }
 
             status.Count = _subscriptions.Get<int>(PlcSymbolMap.Of(_names.Count));
             status.LampOn = _subscriptions.Get<bool>(PlcSymbolMap.Of(_names.LampOn));
```

**Code 14.3 - change** `Nova.ViewModels/Pages/Training/TrainingMonitorViewModel.cs`

```diff
 
         public IAsyncRelayCommand StartCommand { get; }
 
-        private bool CanStart => _training != null;
+        private bool CanStart => _training != null && IsLive;
 
         [ObservableProperty]
         private string _message = string.Empty;
   ...
 
         public ObservableCollection<TrainingValueRow> Rows { get; } = new ObservableCollection<TrainingValueRow>();
 
+        // ---- Exercise 14: the connection ---------------------------------------------------
+
+        [ObservableProperty]
+        private bool _isLive;
+
+        [ObservableProperty]
+        private string _connectionText = "Waiting for PLC";
+
+        partial void OnIsLiveChanged(bool value)
+        {
+            StartCommand.NotifyCanExecuteChanged();
+        }
+
         /// <summary>The tab came on screen.</summary>
         public void Activate()
         {
   ...
             CountText = status.IsLive ? status.Count.ToString() : "-";
             IsLampOn = status.IsLive && status.LampOn;
             ShowRows(status);
+            IsLive = status.IsLive;
+            ConnectionText = status.IsLive ? "PLC connected" : status.Reason;
+            if (!status.IsLive)
+                TemperatureText = "-";
         }
 
         private void ShowRows(TrainingStatus status)
```

**Code 14.4 - change** `Nova.Wpf.App/Views/Pages/Training/TrainingMonitorView.xaml`

```diff
              Background="Transparent">
     <StackPanel Margin="16">
         <TextBlock Style="{StaticResource Audio.Title3}" Text="Monitor"/>
+        <TextBlock Style="{StaticResource Audio.Callout}" Margin="0,4,0,0" Text="{Binding ConnectionText}"/>
 
         <StackPanel Orientation="Horizontal" Margin="0,12,0,0">
             <Button Style="{StaticResource Audio.Button}" Width="160" Content="Test" Command="{Binding TestCommand}"/>
```

**Explanation.** `LiveChanged` already arrives through `Changed` since exercise 8. Only the reaction is new. No code for reconnecting is needed.

**Expected result.** "PLC connected". After a stop: the reason, dashes, Start grey. After the restart, within about 5 s, all is back.

**Testing.** Stop and start the PLC three times. Pull the network cable, if the PLC is another PC.

**Common errors.** Start stays grey after the return: `NotifyCanExecuteChanged` missing.

**Troubleshooting.** Breakpoint in `OnLiveChanged` of the service.

---

### Exercise 15 - Create a complete new screen with UI, backend, TwinCAT mapping and subscription

**Objective.** A new tab **Setting > Line Counter**: live count, running or stopped, and Reset for Level 2 and 3 with a question and an entry in the access log.

**Prerequisites.** Exercises 1 to 14. Section 12.2.

**Files to inspect.** `DoorLockTabViewModel.cs`, `AudioSettingsViewModel.cs`, `AudioSettingsView.xaml`.

```text
+--------------------------------------------------------------+
| [General][Manual][Access Control][Line Counter][...][Log]    |
+--------------------------------------------------------------+
| Line Counter                                                 |
| 1234                                                         |
| Running                                                      |
| [ Reset ]                                                    |
+--------------------------------------------------------------+
```

**Steps**

1. Map `LineCounter` in both JSON files and in `PlcSymbolMap.cs`.
2. Create `ILineCounterService` and `TwincatLineCounterService`; register it.
3. Create `LineCounterTabViewModel`, based on `SettingsTabBase`.
4. Make the ten changes in `AudioSettingsViewModel.cs`.
5. Add the panel to `AudioSettingsView.xaml`.

**Files to create** (3): `Nova.Abstractions/Services/Plc/ILineCounterService.cs`, `Nova.ViewModels/Pages/Setting/Tabs/LineCounterTabViewModel.cs`, `Nova.Wpf.App/Services/Twincat/Training/TwincatLineCounterService.cs`

**Files to modify** (5): `Nova.ViewModels/Pages/Setting/AudioSettingsViewModel.cs`, `Nova.Wpf.App/App.xaml.cs`, `Nova.Wpf.App/Data/PlcSymbols.json`, `Nova.Wpf.App/Services/Twincat/Mapping/PlcSymbolMap.cs`, `Nova.Wpf.App/Views/Pages/Audio/AudioSettingsView.xaml`

**Code 15.1 - new file** `Nova.Abstractions/Services/Plc/ILineCounterService.cs`

```csharp
using System;
using System.Threading.Tasks;

namespace Nova.Abstractions.Services
{
    /// <summary>The line counter of the Setting page: a live count and its reset.</summary>
    public interface ILineCounterService
    {
        /// <summary>False when the symbol map has no names for it: the tab is then not offered.</summary>
        bool IsAvailable { get; }

        /// <summary>Raised on a background thread when a value or the connection changed.</summary>
        event EventHandler Changed;

        IDisposable Follow();

        LineCounterStatus Read();

        Task ResetAsync();
    }

    public sealed class LineCounterStatus
    {
        public bool IsLive { get; set; }

        public string Reason { get; set; } = string.Empty;

        public bool IsRunning { get; set; }

        public int Count { get; set; }
    }
}
```

**Code 15.2 - change** `Nova.Wpf.App/Data/PlcSymbols.json`

```diff
     "Values": [ "GVL_Training.aValues[1]", "GVL_Training.aValues[2]", "GVL_Training.aValues[3]" ], // REAL
   },
 
+  // Setting > Line Counter (example of the UI SOP). These variables must exist in the PLC project.
+  "LineCounter": {
+    "Count": "GVL_LineCounter.nCount",      // DINT
+    "Running": "GVL_LineCounter.bRunning",  // BOOL
+    "Reset": "GVL_LineCounter.bReset"       // BOOL, pulsed 200 ms
+  },
+
   "SensorDisable": {
   }
 }
```

**Code 15.3 - change** `Nova.Wpf.App/Services/Twincat/Mapping/PlcSymbolMap.cs`

```diff
         /// </summary>
         public SensorDisableSymbols SensorDisable { get; set; } = new SensorDisableSymbols();
 
+        /// <summary>Setting &gt; Line Counter.</summary>
+        public LineCounterSymbols LineCounter { get; set; } = new LineCounterSymbols();
+
         /// <summary>The Training page.</summary>
         public TrainingSymbols Training { get; set; } = new TrainingSymbols();
 
   ...
             Parameters = new Dictionary<string, ParameterSymbol>(
                 Parameters ?? new Dictionary<string, ParameterSymbol>(), StringComparer.OrdinalIgnoreCase);
             SensorDisable = SensorDisable ?? new SensorDisableSymbols();
+            LineCounter = LineCounter ?? new LineCounterSymbols();
             Training = Training ?? new TrainingSymbols();
             return this;
         }
   ...
             foreach (var parameter in Parameters)
                 add("Parameters." + parameter.Key, parameter.Value == null ? null : parameter.Value.Symbol);
             add("SensorDisable.Array", SensorDisable.Array);
+            add("LineCounter.Count", LineCounter.Count);
+            add("LineCounter.Running", LineCounter.Running);
+            add("LineCounter.Reset", LineCounter.Reset);
             add("Training.Start", Training.Start);
             add("Training.Temperature", Training.Temperature);
             add("Training.SetPoint", Training.SetPoint);
   ...
         public List<string> Values { get; set; } = new List<string>();
     }
 
+    /// <summary>The line counter of the Setting page.</summary>
+    public sealed class LineCounterSymbols
+    {
+        /// <summary>DINT.</summary>
+        public string Count { get; set; } = string.Empty;
+
+        /// <summary>BOOL.</summary>
+        public string Running { get; set; } = string.Empty;
+
+        /// <summary>BOOL, pulsed.</summary>
+        public string Reset { get; set; } = string.Empty;
+    }
+
     public sealed class CommandSymbols
     {
         /// <summary>START push button, pulsed. Also resumes from pause.</summary>
```

**Code 15.4 - new file** `Nova.Wpf.App/Services/Twincat/Training/TwincatLineCounterService.cs`

```csharp
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Nova.Abstractions.Services;
using Nova.Alarm;
using Nova.Wpf.App.Services.Twincat.Mapping;

namespace Nova.Wpf.App.Services.Twincat
{
    /// <summary>The PLC's line counter: count and running bit subscribed, reset pulsed.</summary>
    public sealed class TwincatLineCounterService : ILineCounterService, IDisposable
    {
        private readonly TwincatPlcConnection _plc;
        private readonly PlcSubscriptions _subscriptions;
        private readonly string _count;
        private readonly string _running;
        private readonly string _reset;

        public event EventHandler Changed;

        public TwincatLineCounterService(TwincatPlcConnection plc, PlcSubscriptions subscriptions, LineCounterSymbols names)
        {
            _plc = plc ?? throw new ArgumentNullException(nameof(plc));
            _subscriptions = subscriptions ?? throw new ArgumentNullException(nameof(subscriptions));
            names = names ?? new LineCounterSymbols();
            _count = PlcSymbolMap.Of(names.Count);
            _running = PlcSymbolMap.Of(names.Running);
            _reset = PlcSymbolMap.Of(names.Reset);

            _subscriptions.ValueChanged += OnValueChanged;
            _subscriptions.LiveChanged += OnLiveChanged;
        }

        public bool IsAvailable => _count.Length > 0 && _running.Length > 0 && _reset.Length > 0;

        public IDisposable Follow()
        {
            return _subscriptions.Follow(new[]
            {
                new KeyValuePair<string, Type>(_count, typeof(int)),     // DINT
                new KeyValuePair<string, Type>(_running, typeof(bool)),  // BOOL
            });
        }

        public LineCounterStatus Read()
        {
            if (!_subscriptions.IsLive)
                return new LineCounterStatus { Reason = _subscriptions.NotLiveReason ?? "PLC not connected" };

            return new LineCounterStatus
            {
                IsLive = true,
                Count = _subscriptions.Get<int>(_count),
                IsRunning = _subscriptions.Get<bool>(_running),
            };
        }

        public Task ResetAsync()
        {
            return Task.Run(() =>
            {
                if (!_plc.IsConnected)
                    throw new InvalidOperationException("the PLC at " + _plc.Address + " is not reachable or not in Run");

                _plc.WriteSymbol(_reset, true);
                try
                {
                    Thread.Sleep(200);
                }
                finally
                {
                    _plc.WriteSymbol(_reset, false);
                }
            });
        }

        private void OnValueChanged(object sender, string symbol)
        {
            if (string.Equals(symbol, _count, StringComparison.OrdinalIgnoreCase)
                || string.Equals(symbol, _running, StringComparison.OrdinalIgnoreCase))
                Changed?.Invoke(this, EventArgs.Empty);
        }

        private void OnLiveChanged(object sender, EventArgs e)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }

        public void Dispose()
        {
            _subscriptions.ValueChanged -= OnValueChanged;
            _subscriptions.LiveChanged -= OnLiveChanged;
        }
    }
}
```

**Code 15.5 - change** `Nova.ViewModels/Pages/Setting/AudioSettingsViewModel.cs`

```diff
                 Cnc.OnShown();
             else if (IsDoorLockTab)
                 DoorLock.OnShown();
+            else if (IsLineCounterTab)
+                LineCounter.OnShown();
         }
 
         /// <summary>Leaving the page abandons an open Hardware Setting dialog.</summary>
   ...
         [ObservableProperty]
         [NotifyPropertyChangedFor(nameof(IsGeneralTab), nameof(IsManualTab), nameof(IsCncTab), nameof(IsAccessControlTab), nameof(IsValveModelTab),
             nameof(IsHiveControlTab), nameof(IsPictureQtyTab), nameof(IsHashKeyTab), nameof(IsPdataMappingTab), nameof(IsLocalizationTab), nameof(IsConfigDescriptionTab),
-            nameof(IsEarlyWarningTab), nameof(IsMaintenanceTab), nameof(IsDoorLockTab), nameof(IsLogTab), nameof(IsChecklistTab), nameof(IsRmsTab))]
+            nameof(IsEarlyWarningTab), nameof(IsMaintenanceTab), nameof(IsDoorLockTab), nameof(IsLogTab), nameof(IsChecklistTab), nameof(IsRmsTab), nameof(IsLineCounterTab))]
         private string _selectedTab = GeneralTab;
 
         public bool IsGeneralTab => SelectedTab == GeneralTab;
   ...
         public bool IsLogTab => Log != null && SelectedTab == Log.Title;
         public bool IsChecklistTab => Checklist != null && SelectedTab == Checklist.Title;
         public bool IsRmsTab => Rms != null && SelectedTab == Rms.Title;
+        public bool IsLineCounterTab => LineCounter != null && SelectedTab == LineCounter.Title;
 
         /// <summary>The manual-operation GUI.</summary>
         public ManualTabViewModel Manual { get; }
   ...
         /// <summary>Lock / unlock for each door; works in any machine mode and holds no manual mode.</summary>
         public DoorLockTabViewModel DoorLock { get; }
 
+        public LineCounterTabViewModel LineCounter { get; }
+
         /// <summary>Activity D: separate Maintenance Checker schedule, validation, and MES upload tab.</summary>
         public MaintenanceChecklistTabViewModel Checklist { get; }
 
   ...
             if (title == EarlyWarning.Title) return EarlyWarning;
             if (title == Maintenance.Title) return Maintenance;
             if (title == DoorLock.Title) return DoorLock;
+            if (title == LineCounter.Title) return LineCounter;
             if (title == Log.Title) return Log;
             if (Checklist != null && title == Checklist.Title) return Checklist;
             if (Rms != null && title == Rms.Title) return Rms;
   ...
             EarlyWarning.Level = AccessLevel;
             Maintenance.Level = AccessLevel;
             DoorLock.Level = AccessLevel;
+            LineCounter.Level = AccessLevel;
             Log.Level = AccessLevel;
             if (Checklist != null)
                 Checklist.Level = AccessLevel;
   ...
             // Any machine mode: it does not hold manual mode (the lock outputs are not driven by the PLC).
             if (IsLoggedIn && DoorLock.IsPresent)
                 wanted.Add(DoorLock.Title);
+            if (IsLoggedIn && LineCounter.IsPresent)
+                wanted.Add(LineCounter.Title);
             wanted.Add(ValveModel.Title);
             if (IsLoggedIn)
                 wanted.Add(HiveControl.Title);
   ...
             IMaintenanceChecklistService checklistService = null,
             IMaintenanceChecklistStore checklistStore = null,
             IMaintenanceChecklistTransport checklistTransport = null,
-            RmsTabViewModel rms = null)
+            RmsTabViewModel rms = null,
+            // The Line Counter tab: the PLC's part count and its reset.
+            ILineCounterService lineCounter = null)
             : base(session, AccessBypass.ConfigAndSettings)
         {
             _profile = profile;
   ...
             ConfigDescription = new ConfigDescriptionTabViewModel(descriptions, localization, dialog);
             EarlyWarning = new EarlyWarningTabViewModel(earlyWarning, dialog, session, accessLog);
             DoorLock = new DoorLockTabViewModel(io, dialog, session, accessLog);
+            LineCounter = new LineCounterTabViewModel(lineCounter, dialog, session, accessLog);
             Maintenance = new MaintenanceTabViewModel(maintenance, mes, hive, csvExport, dialog, session, accessLog, profile,
                 () => accessAdmin != null && accessAdmin.Settings != null ? accessAdmin.Settings.ProjectCode : string.Empty);
             Rms = rms;
```

**Code 15.6 - new file** `Nova.ViewModels/Pages/Setting/Tabs/LineCounterTabViewModel.cs`

```csharp
using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nova.Abstractions.Services;

namespace Nova.ViewModels.Pages.Audio
{
    /// <summary>The Setting page's Line Counter tab: the PLC's part count, and Reset for Level 2 and 3.</summary>
    public sealed partial class LineCounterTabViewModel : SettingsTabBase
    {
        private readonly ILineCounterService _counter;
        private readonly IDialogService _dialog;
        private readonly IAppSession _session;
        private readonly IAccessLog _log;
        private IDisposable _following;

        public LineCounterTabViewModel(ILineCounterService counter, IDialogService dialog, IAppSession session, IAccessLog log)
        {
            _counter = counter;
            _dialog = dialog;
            _session = session;
            _log = log;
            ResetCommand = new AsyncRelayCommand(ResetAsync, () => CanEdit && IsLive);
        }

        public override string Title => "Line Counter";

        public bool IsPresent => _counter != null && _counter.IsAvailable;

        public IAsyncRelayCommand ResetCommand { get; }

        [ObservableProperty]
        private bool _isLive;

        [ObservableProperty]
        private bool _isRunning;

        [ObservableProperty]
        private string _countText = "-";

        [ObservableProperty]
        private string _statusText = "Waiting for PLC";

        partial void OnIsLiveChanged(bool value)
        {
            ResetCommand.NotifyCanExecuteChanged();
        }

        protected override void OnLevelChanged()
        {
            ResetCommand.NotifyCanExecuteChanged();
        }

        public override void OnShown()
        {
            if (!IsPresent || _following != null)
                return;

            _counter.Changed += OnCounterChanged;
            _following = _counter.Follow();
            Refresh();
        }

        public override void OnHidden()
        {
            if (_following == null)
                return;

            _counter.Changed -= OnCounterChanged;
            _following.Dispose();
            _following = null;
        }

        private void OnCounterChanged(object sender, EventArgs e)
        {
            OnUi(Refresh); // SettingsTabBase: runs it on the UI thread
        }

        private void Refresh()
        {
            if (_following == null)
                return;

            LineCounterStatus status = _counter.Read();
            IsLive = status.IsLive;
            IsRunning = status.IsLive && status.IsRunning;
            CountText = status.IsLive ? status.Count.ToString() : "-";
            StatusText = !status.IsLive ? status.Reason : status.IsRunning ? "Running" : "Stopped";
        }

        private async Task ResetAsync()
        {
            if (!_dialog.Confirm("Set the line counter back to 0?", Title))
                return;

            try
            {
                await _counter.ResetAsync();
                if (_log != null && _session != null)
                    _log.Action(_session.UserName, (int)_session.Level, "reset the line counter");
            }
            catch (Exception ex)
            {
                _dialog.ShowError("The line counter could not be reset: " + ex.Message, Title);
            }
        }
    }
}
```

**Code 15.7 - change** `Nova.Wpf.App/Views/Pages/Audio/AudioSettingsView.xaml`

```diff
             </Grid>
         </Border>
 
+        <!-- LINE COUNTER. Any signed-in level sees it; Reset is Level 2 and 3. -->
+        <Border Grid.Row="1" Style="{StaticResource Audio.Card}" DataContext="{Binding LineCounter}"
+                Visibility="{Binding DataContext.IsLineCounterTab, RelativeSource={RelativeSource AncestorType=UserControl}, Converter={StaticResource BoolToVisibility}}">
+            <StackPanel Margin="16,12">
+                <TextBlock Style="{StaticResource Audio.Title3}" Text="Line Counter"/>
+                <TextBlock Style="{StaticResource Audio.LargeTitle}" Margin="0,12,0,0" Text="{Binding CountText}"/>
+                <TextBlock Text="{Binding StatusText}">
+                    <TextBlock.Style>
+                        <Style TargetType="TextBlock" BasedOn="{StaticResource Audio.Headline}">
+                            <Setter Property="Foreground" Value="Gray"/>
+                            <Style.Triggers>
+                                <DataTrigger Binding="{Binding IsRunning}" Value="True">
+                                    <Setter Property="Foreground" Value="{DynamicResource Audio.Link.ConnectedBrush}"/>
+                                </DataTrigger>
+                            </Style.Triggers>
+                        </Style>
+                    </TextBlock.Style>
+                </TextBlock>
+                <Button Style="{StaticResource Audio.FilledButton}" Width="140" HorizontalAlignment="Left" Margin="0,16,0,0"
+                        Content="Reset" Command="{Binding ResetCommand}"/>
+            </StackPanel>
+        </Border>
+
         <!-- ============================================================== -->
         <!-- EARLY WARNING (S17 X3). Level 2 and 3: the test box and the     -->
         <!-- enable / disable switch (ticked = disabled, as the spec draws). -->
```

**Code 15.8 - change** `Nova.Wpf.App/App.xaml.cs`

```diff
             // The Home page's Homing button: sets the PLC's home command bit TRUE and
             // waits for the PLC's homing-done bit. The PLC owns the homing sequence.
             services.AddSingleton<ITrainingService>(sp => new TwincatTrainingService(plc, subscriptions, plcMap.Training));
+            services.AddSingleton<ILineCounterService>(sp => new TwincatLineCounterService(plc, subscriptions, plcMap.LineCounter));
             services.AddSingleton<IHomingService>(new TwincatHomingService(
                 plc,
                 subscriptions,
```

**Explanation.** `IsPresent` hides the tab on a machine whose map has no counter. `CanEdit` comes from the base class and follows the login. The Setting page calls `OnShown` and `OnHidden`, which follow and release the values.

**Expected result.** The tab stands after Access Control (after Door Lock, when the machine has one).

**Testing.** (a) Level 1: Reset is grey. (b) Level 2: Reset asks, then pulses `bReset`. Let your PLC set `nCount := 0` on it. (c) Change to General: the values are released. (d) Map blank: the tab is not offered. (e) PLC away: dash and reason, Reset grey. (f) Log out while the tab is open: the page goes back to General.

**Common errors.** The tab is there but shows no value: `TabFor` or the `OnNavigatedTo` line is missing.

**Troubleshooting.** Breakpoint in `OnShown`. Not reached: `TabFor`. Reached: check `Follow` and the types.

---

### 33.16 After the exercises

1. Can you do each point of section 38.3 without help?
2. Remove the training code: `git switch main`. Your branch stays as a reference.
3. Delete `C:\TEAL\DataTraining`, and set `TealDataDirectory` back.

---

## 34. Complete File and Class Reference

### How to read it

- Generated from the source on 2026-12-29: every `.cs` and `.xaml` file of the solution except `AssemblyInfo.cs`.
- **Purpose** is the first sentence of the comment at the class. A file with several classes shows its main class.
- "No summary comment in the code" means exactly that; the purpose was not guessed.
- **Related Screen** N/A: used by several screens or by none.

### 34.1 Master.Configuration

| File Path | Class Name | Purpose | Related Screen | Related Backend | TwinCAT Usage |
|---|---|---|---|---|---|
| `Master.Configuration/ConfigGlobalClass.cs` | `ConfigGlobalClass` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Master.Configuration/Enum/Analog_Input.cs` | `Analog_Input` | List of named values | N/A | N/A | N/A |
| `Master.Configuration/Enum/CCDs.cs` | `CCDs` | List of named values | N/A | N/A | N/A |
| `Master.Configuration/Enum/CardType.cs` | `CardType` | List of named values | N/A | N/A | N/A |
| `Master.Configuration/Enum/Cards.cs` | `Cards` | List of named values | N/A | N/A | N/A |
| `Master.Configuration/Enum/Cylinders.cs` | `Cylinders` | List of all cylinders. TE010 cylinders, from the IO list (valve kits 1-4 and their reed switches); same order as Data\Cylinders.json. | N/A | N/A | N/A |
| `Master.Configuration/Enum/EAxis.cs` | `EAxis` | Enum Variable for Axis parameters | N/A | N/A | N/A |
| `Master.Configuration/Enum/EInput.cs` | `EInput` | Enum of every digital input point on the machine. | N/A | N/A | N/A |
| `Master.Configuration/Enum/EOutput.cs` | `EOutput` | Enum of every digital output point on the machine. | N/A | N/A | N/A |
| `Master.Configuration/Enum/ESensor.cs` | `ESensor` | List of named values | N/A | N/A | N/A |
| `Master.Configuration/Enum/Pdca.cs` | `Pdca` | List of named values | N/A | N/A | N/A |
| `Master.Configuration/Enum/Robots.cs` | `Robots` | List of named values | N/A | N/A | N/A |
| `Master.Configuration/Enum/Scanners.cs` | `Scanners` | List of named values | N/A | N/A | N/A |
| `Master.Configuration/Enum/Servos.cs` | `Servos` | List of all Servos, in the order of Data\Servos.json (each one's Id is its PLC array index). | N/A | N/A | N/A |
| `Master.Configuration/Enum/Steppers.cs` | `Steppers` | List of all I/O steppers (Data\Steppers.json). | N/A | N/A | N/A |
| `Master.Configuration/Enum/Vacuums.cs` | `Vacuums` | List of all Vacuum. Generated from the real machine profile under Nova.Wpf.App\Data. | N/A | N/A | N/A |
| `Master.Configuration/Loaders/CCDObjects.cs` | `CCDObjects` | The library vision device for each member of the Master.Configuration.CCDs enum configured in Data\CCDs.json. | N/A | N/A | Through the Teal library |
| `Master.Configuration/Loaders/CardManager.cs` | `CardManager` | The Beckhoff card (the PLC's ADS connection) described by CardsConfiguration.json. | N/A | N/A | Through the Teal library |
| `Master.Configuration/Loaders/CylinderObjects.cs` | `CylinderObjects` | The library cylinder for each member of Cylinders configured in Data\Cylinders.json. | N/A | N/A | Through the Teal library |
| `Master.Configuration/Loaders/DIDO.cs` | `DIDO` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Master.Configuration/Loaders/DeviceObjects.cs` | `DeviceObjects` | Creates the Beckhoff library object for every device of the machine - steppers, servos, cylinders, vacuums, CCDs, scanners and robots - all on the one PLC card. | N/A | N/A | Through the Teal library |
| `Master.Configuration/Loaders/PdcaObject.cs` | `PdcaObject` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Master.Configuration/Loaders/RobotObjects.cs` | `RobotObjects` | The library robot for each member of the Master.Configuration.Robots enum configured in Data\Robots.json. | N/A | N/A | Through the Teal library |
| `Master.Configuration/Loaders/ScannerObjects.cs` | `ScannerObjects` | The library scanner for each member of the Master.Configuration.Scanners enum configured in Data\Scanners.json. | N/A | N/A | Through the Teal library |
| `Master.Configuration/Loaders/ServoObjects.cs` | `ServoObjects` | The library servo axis for each member of Servos configured in Data\Servos.json. | N/A | N/A | Through the Teal library |
| `Master.Configuration/Loaders/StepperObjects.cs` | `StepperObjects` | The library stepper for each member of Steppers configured in Data\Steppers.json. | N/A | N/A | Through the Teal library |
| `Master.Configuration/Loaders/VacuumObjects.cs` | `VacuumObjects` | The library vacuum for each member of Vacuums configured in Data\Vacuums.json. | N/A | N/A | Through the Teal library |
| `Master.Configuration/MachineConfiguration.cs` | `MachineConfiguration` | Reads the machine's device configuration from the Data folder into ConfigGlobalClass, and writes back the positions taught on the recipe screens. | N/A | N/A | N/A |
| `Master.Configuration/Model/AxisParam.cs` | `AxisParam` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Master.Configuration/Model/AxisPosition.cs` | `AxisPosition` | A position taught on a servo (Servos.json ConfiguredPositions): a row of its gantry module's recipe. | N/A | N/A | N/A |
| `Master.Configuration/Model/CardConfiguration.cs` | `CardConfiguration` | CardsConfiguration.json: the library's CardProperties, property for property, plus the arrays of the TCP devices. | N/A | N/A | N/A |
| `Master.Configuration/Model/CylinderConfiguration.cs` | `CylinderConfiguration` | One entry of Cylinders.json: the library's CylinderProperties, property for property. | N/A | N/A | N/A |
| `Master.Configuration/Model/GantryConfiguration.cs` | `GantryConfiguration` | One gantry of Gantry.json: its Name and the PLC gantry its recipe goes to. | N/A | N/A | N/A |
| `Master.Configuration/Model/GantryRoot.cs` | `GantryRoot` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Master.Configuration/Model/IOParam.cs` | `IOParam` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Master.Configuration/Model/NetworkDeviceConfiguration.cs` | `NetworkDeviceConfiguration` | One entry of Scanners.json (and, with VisionConfiguration, CCDs.json): the library's NetworkDeviceProperties, property for property, with Id as the device's index in the PLC array. | N/A | N/A | N/A |
| `Master.Configuration/Model/RobotConfiguration.cs` | `RobotConfiguration` | One entry of Robots.json: the library's RobotProperties, property for property. | N/A | N/A | N/A |
| `Master.Configuration/Model/ServoConfiguration.cs` | `ServoConfiguration` | One entry of Servos.json: the library's AxisProperties, property for property, plus the positions taught on the recipe screens, which only the HMI uses. | N/A | N/A | N/A |
| `Master.Configuration/Model/SocketClientConfiguration.cs` | `SocketClientConfiguration` | The address of one TCP device. | N/A | N/A | N/A |
| `Master.Configuration/Model/StepperConfiguration.cs` | `StepperConfiguration` | One entry of Steppers.json: the library's StepperProperties, property for property. | N/A | N/A | N/A |
| `Master.Configuration/Model/VacuumConfiguration.cs` | `VacuumConfiguration` | One entry of Vacuums.json: the library's VacuumProperties, property for property. | N/A | N/A | N/A |
| `Master.Configuration/Model/VisionConfiguration.cs` | `VisionConfiguration` | One entry of CCDs.json: the library's VisionProperties, property for property. | N/A | N/A | N/A |

### 34.2 Master.Repository

| File Path | Class Name | Purpose | Related Screen | Related Backend | TwinCAT Usage |
|---|---|---|---|---|---|
| `Master.Repository/Interface/IDataAccess.cs` | `IDataAccess` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Master.Repository/MasterDatabase.cs` | `MasterDatabase` | The one way into TEAL_Master (SQL Server). | N/A | N/A | N/A |
| `Master.Repository/Model/AlarmData.cs` | `AlarmData` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Master.Repository/Model/GlueData.cs` | `GlueHealthData` | One row of [GlueHealthData]: one gantry's cartridge and nozzle figures at a time. | N/A | N/A | N/A |
| `Master.Repository/Model/HealthData.cs` | `HealthData` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Master.Repository/Model/OEEData.cs` | `OEEData` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Master.Repository/Model/OpenAlarm.cs` | `OpenAlarm` | One row of [Alarms] that has no EndTime yet: an alarm still active. | N/A | N/A | N/A |
| `Master.Repository/Model/ProductionData.cs` | `ProductionData` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Master.Repository/Model/ProductionDataHourly.cs` | `ProductionDataHourly` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Master.Repository/Model/Shift.cs` | `Shift` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Master.Repository/Model/ShiftData.cs` | `ShiftData` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Master.Repository/Repositories/AlarmHistoryRepository.cs` | `AlarmHistoryRepository` | IAlarmHistoryRepository over IDataAccess: the [Alarms] rows Nova.Alarm saves as PLC alarms start and end (InsertAlarm, UpdateAlarmEndTime, GetOpenAlarms). | N/A | implements `IAlarmHistoryRepository` | N/A |
| `Master.Repository/Repositories/AlarmLogRepository.cs` | `AlarmLogRepository` | IAlarmLogRepository backed by the V3 data access layer (IDataAccess). | N/A | implements `IAlarmLogRepository` | N/A |
| `Master.Repository/Repositories/CustomLogRepository.cs` | `CustomLogRepository` | ICustomLogRepository over the [CustomLog_...] tables. | N/A | implements `ICustomLogRepository` | N/A |
| `Master.Repository/Repositories/GlueDataRepository.cs` | `GlueDataRepository` | IGlueDataRepository over [GlueWeighingData], [GlueRegressionData] and [GlueHealthData] (Master.DB.Scripts\GlueData.sql), the same way ProductionRecorder works over [ProductionData]. | N/A | implements `IGlueDataRepository` | N/A |
| `Master.Repository/Repositories/HealthStateHistory.cs` | `HealthStateHistory` | The Home page's State Changes chart from [HealthData]: the run / idle / down segments MachineHealthRecorder writes from the PLC's E_MachineState, read back as state changes (RunTime = 1 running, IdleTime = 2 idle, DownTime = 5 ... | N/A | implements `IHiveStateHistory` | N/A |
| `Master.Repository/Repositories/ProductionRecorder.cs` | `ProductionRecorder` | IProductionRecorder over [ProductionData]: one row per finished unit, the rows ProductionRepository reads back for the Home and Data pages. | N/A | implements `IProductionRecorder` | N/A |
| `Master.Repository/Repositories/ProductionRepository.cs` | `ProductionRepository` | IProductionRepository backed by the V3 data access layer. | N/A | implements `IProductionRepository` | N/A |
| `Master.Repository/Repositories/ReportRepository.cs` | `ReportRepository` | IReportRepository over the V3 data access layer. | N/A | implements `IReportRepository` | N/A |
| `Master.Repository/Repositories/ShiftSettingsRepository.cs` | `ShiftSettingsRepository` | IShiftSettingsRepository over the V3 data access layer, calling the same three IDataAccess members Master.UI's Settings form uses: GetShiftMasterData, UpdateShiftMasterData and UpdateShiftPlannedDowntime. | N/A | implements `IShiftSettingsRepository` | N/A |
| `Master.Repository/SQLDataAccess.Glue.cs` | `SQLDataAccess` | The glue tables of the Data page's Glue and Health tabs (Master.DB.Scripts\GlueData.sql). | N/A | implements `IDataAccess` | N/A |
| `Master.Repository/SQLDataAccess.cs` | `SQLDataAccess` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |

### 34.3 Master.Scheduler

| File Path | Class Name | Purpose | Related Screen | Related Backend | TwinCAT Usage |
|---|---|---|---|---|---|
| `Master.Scheduler/DeleteAlarmDataJob.cs` | `DeleteAlarmDataJob` | No summary comment in the code; the name is the only description | N/A | implements `IJob` | N/A |
| `Master.Scheduler/DeleteCustomLogDataJob.cs` | `DeleteCustomLogDataJob` | Deletes the rows of every [CustomLog_...] table older than App.config RetentionDaysForCustomLogData. | N/A | implements `IJob` | N/A |
| `Master.Scheduler/DeleteFilesJob.cs` | `DeleteFilesJob` | No summary comment in the code; the name is the only description | N/A | implements `IJob` | N/A |
| `Master.Scheduler/DeleteGlueDataJob.cs` | `DeleteGlueDataJob` | Deletes the glue weighing and glue health rows older than App.config RetentionDaysForGlueData (100 when missing). | N/A | implements `IJob` | N/A |
| `Master.Scheduler/DeleteHealthDataJob.cs` | `DeleteHealthDataJob` | No summary comment in the code; the name is the only description | N/A | implements `IJob` | N/A |
| `Master.Scheduler/DeleteOEEDataJob.cs` | `DeleteOEEDataJob` | No summary comment in the code; the name is the only description | N/A | implements `IJob` | N/A |
| `Master.Scheduler/DeleteProductionDataJob.cs` | `DeleteProductionDataJob` | No summary comment in the code; the name is the only description | N/A | implements `IJob` | N/A |
| `Master.Scheduler/DeleteShiftStatusDataJob.cs` | `DeleteShiftStatusDataJob` | No summary comment in the code; the name is the only description | N/A | implements `IJob` | N/A |
| `Master.Scheduler/ScheduleJobs.cs` | `ScheduleJobs` | The HMI's scheduled housekeeping (Quartz): - every 2 min, the CSV files under App.config LogFilePath older than RetentionDaysForCSV; - every StatusRefreshSeconds, the current shift's status, OEE and the shift change; - daily at... | N/A | N/A | N/A |
| `Master.Scheduler/ShiftStatusRefresher.cs` | `ShiftStatusRefresherJob` | Every StatusRefreshSeconds: closes the shift that has ended (V3's ShiftMonitor: its final status and ProductionData.csv), moves to the current one, then recalculates the current shift's status and OEE. | N/A | implements `IJob` | N/A |

### 34.4 Master.Sequences

| File Path | Class Name | Purpose | Related Screen | Related Backend | TwinCAT Usage |
|---|---|---|---|---|---|
| `Master.Sequences/FiveAxisCalibration.cs` | `FiveAxisCalibration` | The 5 axis calibration. The 5-Axis tab's Start button calls Start, Stop calls Stop, Reset calls Reset. | N/A | `IAxisService`, `ICncAxisProvider`, `IFiveAxisMotion` | N/A |
| `Master.Sequences/FiveAxisMaths.cs` | `FiveAxisMaths` | The SOP's formulas for the 5 axis calibration. | N/A | N/A | N/A |
| `Master.Sequences/FiveAxisVision.cs` | `FiveAxisVision` | The camera PC the 5 axis calibration takes its 36 pictures with. | N/A | implements `IDisposable` | N/A |
| `Master.Sequences/Models/CameraCalibrationResult.cs` | `CameraCalibrationResult` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Master.Sequences/Models/FiveAxisPose.cs` | `FiveAxisPose` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Master.Sequences/Models/FiveAxisResult.cs` | `FiveAxisResult` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Master.Sequences/Models/FiveAxisSettings.cs` | `FiveAxisSettings` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Master.Sequences/Models/FiveAxisValidationPoint.cs` | `FiveAxisValidationPoint` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Master.Sequences/Models/KinematicParameters.cs` | `KinematicParameters` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Master.Sequences/Models/VisionCapture.cs` | `VisionCapture` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |

### 34.5 Master.SharedUtilities

| File Path | Class Name | Purpose | Related Screen | Related Backend | TwinCAT Usage |
|---|---|---|---|---|---|
| `Master.SharedUtilities/GlobalClass.cs` | `GlobalClass` | The state ShiftStatusHelper works on, as in V3. | N/A | N/A | N/A |
| `Master.SharedUtilities/Model/MachineHealth.cs` | `MachineHealth` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Master.SharedUtilities/Model/ShiftStatus.cs` | `ShiftStatus` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Master.SharedUtilities/ShiftStatusHelper.cs` | `ShiftStatusHelper` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Master.SharedUtilities/StatusDataCalculator.cs` | `StatusDataCalculator` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |

### 34.6 Nova.Abstractions

| File Path | Class Name | Purpose | Related Screen | Related Backend | TwinCAT Usage |
|---|---|---|---|---|---|
| `Nova.Abstractions/Data/AccessLevel.cs` | `AccessLevel` | Operator access level, per Audio SW DFM v5.4 slide 39 "User Level" and slide 44. | N/A | N/A | N/A |
| `Nova.Abstractions/Data/AppPageNames.cs` | `AppPageNames` | Routing key for every navigable page. | N/A | N/A | N/A |
| `Nova.Abstractions/Data/AudioIconState.cs` | `AudioIconState` | The four appearances an indicator button in the Audio/Home GUI can take, as named by Audio SW DFM v5.4 slide 39 "Indicator Legend". | N/A | N/A | N/A |
| `Nova.Abstractions/Data/HiveState.cs` | `HiveState` | The machine state shown on the HIVE status chip in the indicator bar. | N/A | N/A | N/A |
| `Nova.Abstractions/Data/Models/DataModels.cs` | `DataModels` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Nova.Abstractions/Data/Models/DispenserModels.cs` | `GlueCalibrationPoint` | One calibration point behind a glue regression. | N/A | N/A | N/A |
| `Nova.Abstractions/Data/Models/DynamicTableModels.cs` | `DynamicTableDocument` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Nova.Abstractions/Data/Models/PdataMappingModels.cs` | `PdataMachineConfig` | A saved machine profile: which PDATA fields are checked, the grid behind them, and the generated query lines. | N/A | N/A | N/A |
| `Nova.Abstractions/Data/Models/RecipeModels.cs` | `CncAxisMotion` | How one axis goes to a CNC position; 0 = not set. | N/A | N/A | N/A |
| `Nova.Abstractions/Data/Models/SettingsModels.cs` | `AeLimitRecord` | One servo's parameters, as Data\Servos.json holds them (the component's own file). | N/A | N/A | N/A |
| `Nova.Abstractions/Data/ProductSku.cs` | `ProductSku` | Product type selected on the Settings page, which colours the station ID in the indicator bar. | N/A | N/A | N/A |
| `Nova.Abstractions/Data/Repositories/IAlarmHistoryRepository.cs` | `IAlarmHistoryRepository` | Write side of the persisted alarm log: the [Alarms] rows Nova.Alarm saves as PLC alarms start and end. | N/A | N/A | N/A |
| `Nova.Abstractions/Data/Repositories/IAlarmLogRepository.cs` | `IAlarmLogRepository` | Read side of the persisted alarm log. | N/A | N/A | N/A |
| `Nova.Abstractions/Data/Repositories/ICustomLogRepository.cs` | `ICustomLogRepository` | Saves custom log rows, each log in its own table (Master.DB.Scripts\CustomLogTables.sql). | N/A | N/A | N/A |
| `Nova.Abstractions/Data/Repositories/IGlueDataRepository.cs` | `IGlueDataRepository` | The Data page's Glue and Health figures in TEAL_Master: [GlueWeighingData] (one row per weighing), [GlueRegressionData] (one row per calibration) and [GlueHealthData] (one row per gantry each time its counters change, at most o... | N/A | N/A | N/A |
| `Nova.Abstractions/Data/Repositories/IProductionRecorder.cs` | `IProductionRecorder` | Write side of the production record: one row per finished unit, in the table the Home and Data pages read through IProductionRepository. | N/A | N/A | N/A |
| `Nova.Abstractions/Data/Repositories/IProductionRepository.cs` | `IProductionRepository` | Read side of the production record, for the Home screen's UPH chart and the Reports → Production Data table. | N/A | N/A | N/A |
| `Nova.Abstractions/Data/Repositories/IReportRepository.cs` | `IReportRepository` | The two stored-procedure reports behind Reports → Production. | N/A | N/A | N/A |
| `Nova.Abstractions/Data/Repositories/IShiftSettingsRepository.cs` | `IShiftSettingsRepository` | Shift configuration behind Settings → General, matching what V3's Settings form does through IDataAccess: read the shift master, edit a shift's window, and record planned downtime / break time for a shift-date. | N/A | N/A | N/A |
| `Nova.Abstractions/Hardware/Delegates/ReadDIDelegate.cs` | `ReadDIDelegate` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Nova.Abstractions/Hardware/Enum/ContactType.cs` | `ContactType` | List of named values | N/A | N/A | N/A |
| `Nova.Abstractions/Hardware/IAxis.cs` | `IAxis` | Represents a single physical or virtual motion axis. | N/A | N/A | N/A |
| `Nova.Abstractions/Hardware/ICylinder.cs` | `ICylinder` | One pneumatic cylinder as the Manual screen drives it. | N/A | N/A | N/A |
| `Nova.Abstractions/Hardware/ILiveStatus.cs` | `ILiveStatus` | A device whose live status is only kept up to date while something shows it. | N/A | N/A | N/A |
| `Nova.Abstractions/Hardware/IStepper.cs` | `IStepper` | A stepper motor as the Manual screen drives it. | N/A | N/A | N/A |
| `Nova.Abstractions/Hardware/IVacuum.cs` | `IVacuum` | One vacuum unit as the Manual screen drives it. | N/A | N/A | N/A |
| `Nova.Abstractions/Hardware/Interfaces/INetworkProtocol.cs` | `INetworkProtocol` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Nova.Abstractions/Hardware/Models/AxisStatusSnapshot.cs` | `AxisStatusSnapshot` | Point-in-time read-back of a single axis: live position/speed plus the status flags the Manual screen displays. | N/A | N/A | N/A |
| `Nova.Abstractions/Hardware/Models/CylinderStatusSnapshot.cs` | `CylinderStatusSnapshot` | Point-in-time read-back of one pneumatic cylinder: the aggregate extend/ retract/interlock state plus per-sensor reed states (in the same order as the cylinder's configured sense addresses), for the Manual state board. | N/A | N/A | N/A |
| `Nova.Abstractions/Hardware/Models/Device.cs` | `Device` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Nova.Abstractions/Hardware/Models/IOPointSnapshot.cs` | `IOPointSnapshot` | One digital IO point (input or output) as defined by the machine's Data\Config.csv row: the bit number within its bank, the logical name the engine uses, the wiring address label (e.g. "X0-05" / "Y0-03"), and its last-read state. | N/A | N/A | N/A |
| `Nova.Abstractions/Hardware/Models/LoadCellStatusSnapshot.cs` | `LoadCellStatusSnapshot` | Point-in-time read-back of a loadcell channel (value in kg). | N/A | N/A | N/A |
| `Nova.Abstractions/Hardware/Models/VacuumStatusSnapshot.cs` | `VacuumStatusSnapshot` | Point-in-time read-back of one vacuum unit: the feedback-input state (vacuum sensed) plus the last commanded mode, for the Manual vacuum tab. | N/A | N/A | N/A |
| `Nova.Abstractions/Machine/Enums/DeviceBypassKind.cs` | `DeviceBypassKind` | List of named values | N/A | N/A | N/A |
| `Nova.Abstractions/Machine/Enums/MachineStatus.cs` | `MachineStatus` | List of named values | N/A | N/A | N/A |
| `Nova.Abstractions/Machine/Enums/OperationMode.cs` | `OperationMode` | List of named values | N/A | N/A | N/A |
| `Nova.Abstractions/Machine/Interfaces/IMachineOrchestrator.cs` | `IMachineOrchestrator` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Nova.Abstractions/Machine/SequenceStateContracts.cs` | `DfmSequenceCatalog` | Machine-type-specific sequence mapping table from Audio SW DFM v5.6 page 13. | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Access/IAccessControlAdmin.cs` | `IAccessControlAdmin` | Maintains the local access list and the access-control settings - the Access Control tab of the Setting page (Access Control V5.1, S1.2.2 and S1.2.3). | Login, Setting > Access Control | N/A | N/A |
| `Nova.Abstractions/Services/Access/IAccessControlService.cs` | `IAccessControlService` | The access check behind the login pop-up - Audio SW DFM v5.4 slides 44 and 52. | Login, Setting > Access Control | N/A | N/A |
| `Nova.Abstractions/Services/Access/IAccessLog.cs` | `IAccessLog` | Records access events to the machine log. | Login, Setting > Access Control | N/A | N/A |
| `Nova.Abstractions/Services/Access/IAppSession.cs` | `IAppSession` | Who is signed in at this terminal, and at what level. | Login, Setting > Access Control | implements `INotifyPropertyChanged` | N/A |
| `Nova.Abstractions/Services/Access/IBadgePrompt.cs` | `IBadgePrompt` | Asks the operator to swipe a badge, for view models that need one - the card-scan window of Audio SW DFM v5.4 slides 37 and 50, checked against the access list. | Login, Setting > Access Control | N/A | N/A |
| `Nova.Abstractions/Services/Calibration/FiveAxisTeach.cs` | `FiveAxisTeach` | Both 5 axis tables of one station, as the sequence gets them. | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Devices/IAxisMonitorService.cs` | `IAxisMonitorService` | Publishes live axis status snapshots for UI binding — one event each time an axis's status changes (so possibly none for an axis standing still: take the starting value from IAxis.ReadStatus). | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Devices/IAxisService.cs` | `IAxisService` | The global orchestrator for all axes in the machine. | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Devices/ICcdImageSource.cs` | `ICcdImageSource` | The images the vision software is saving, for the Vision page: "shows all CCD images for current running units" (slide 61). | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Devices/ICncAxisProvider.cs` | `ICncAxisProvider` | The axes of the CNC channels (the two dispensing stations), for the Recipe page's CNC tab to jog and teach. | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Devices/ICncChannelService.cs` | `ICncChannelService` | The PLC's CNC channel interface (GVL_Channel_Interface: ST_UI_To_PLC to the PLC, ST_PLC_To_UI back): modes, cycle start / stop, reset, feed override, program and MDI strings, jog, M-code acknowledges, VE variables and the singl... | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Devices/ICncHmiLauncher.cs` | `ICncHmiLauncher` | Starts Beckhoff's CNC HMI (Beckhoff.App.Shell.Core.exe), a separate program with its own window and its own ADS connection to the PLC. | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Devices/ICommDeviceService.cs` | `ICommDeviceService` | Registry of TCP comm devices (CCD, Scanner, SFC), config-driven from the machine's *.json files. | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Devices/IConnectionStatusService.cs` | `IConnectionStatusService` | Live connection state for the machine's external devices. | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Devices/ICylinderService.cs` | `ICylinderService` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Devices/IDigitalIOService.cs` | `IDigitalIOService` | Live digital IO for the whole machine. | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Devices/IHomingService.cs` | `IHomingService` | The machine's Homing button. | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Devices/ILoadCellMonitorService.cs` | `ILoadCellMonitorService` | Publishes live loadcell snapshots for UI binding. | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Devices/IRobotIOService.cs` | `IRobotIOService` | The robots' EtherCAT I/O, read from the PLC - separate from the machine's digital IO (IDigitalIOService), which does not include it. | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Devices/ISensorService.cs` | `ISensorService` | Live sensor states and unit positions for the Sensor Connection Dashboard, and the request to disable a non-critical sensor. | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Devices/IServiceLinkStatus.cs` | `IServiceLinkStatus` | The state of one outside service's link, for the station card's link row (Audio SW DFM v5.4 slide 43: green when connected, red when not). | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Devices/IStepperService.cs` | `IStepperService` | Registry of all steppers (axis-based and IO conveyors), injected into ViewModels the same way IAxisService is for servos. | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Devices/IVacuumService.cs` | `IVacuumService` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Hive/IErrorCodeCatalog.cs` | `IErrorCodeCatalog` | Translates the PLC's alarm codes into the DFM's (Data\HiveErrorCodes.csv), so the Alarm page shows "Follow error code definition" / "Follow error type definition" (slide 56) - the same code HIVE was given. | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Hive/IHiveControl.cs` | `IHiveControl` | The HIVE Control tab of the Setting page (S4.1 Extra Log for Hive Remote Qualification, page 5), and what other screens need to know about the HIVE state. | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Hive/IHiveStateHistory.cs` | `IHiveStateHistory` | The state changes the machine has made, for the Home page's State Changes chart (Audio SW DFM v5.4 slide 43: "shows past 7 days' state data"). | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Hive/IHiveStatePrompt.cs` | `IHiveStatePrompt` | The HIVE state as the indicator bar shows it, and the pop-ups that let a level 2/3 operator change it (Audio SW DFM v5.4, slides 47 and 49). | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Logging/IActiveAlarmService.cs` | `IActiveAlarmService` | Live view of the alarms standing right now — the WPF counterpart of V3's HomeScreen.UpdateLiveAlarmGrid(), which re-read AlarmHelper.g_lstAlarmInfo.Where(a => alarmHappen) once a second. | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Logging/ICsvExportService.cs` | `ICsvExportService` | Saves a loaded report to CSV, the only export V3 has — every report screen (Report_Screen's three tabs and AlarmScreen) offers SaveFileDialog -> writeCSV and nothing else. | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Logging/ILogFolderService.cs` | `ILogFolderService` | Access to the machine's running-log folder (V3: App.config "LogFilePath", e.g. | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Logging/IRunningLogService.cs` | `IRunningLogService` | Feed of the machine's running log — the same stream V3's HomeScreen showed in its Running Log list, drained from Teal.Library.Log.Logger's queue that every Logger.WriteLog call across Master.Configuration, Master.Monitor and th... | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Mes/IEarlyWarning.cs` | `IEarlyWarning` | S17 Early Warning For Identifying Common Defect Factors (X3): after each unit passes the station MES is asked GET_SMART_FA_ALTER_MSG; an answer of false opens a warning pop-up with MES's text. | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Mes/IHashKeyService.cs` | `IHashKeyService` | The hash keys HIVE gets with every machine_state payload (slide 12) and the PD-15 hash-key page (S3.6): which file each key tracks, their live values, the CSV export and the upload to MES. | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Mes/IMaintenanceChecklistService.cs` | `IMaintenanceChecklistService` | All 27 sample maintenance checklist rows defined in Audio SW DFM v5.6 page 34: Rows 1-17 Daily (24h, #F1CDB1), Rows 18-21 Weekly (168h, #F9DA78), Rows 22-27 Monthly (720h, #A5C2E3). | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Mes/IMesClient.cs` | `IMesClient` | The MES WebAPI used by the machine GUI: /api/Assy/GetCmdResult, one endpoint whose command is named by pCmd (Access Control V5.1, S3.1 PD-04, S3.6 PD-15 and the FATP API list). | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Mes/IPictureQuantityCheck.cs` | `IPictureQuantityCheck` | Audio Picture Upload Quantity Check (T5, X7): every unit's picture count is recorded against the Pic_Upload_quantity spec limits, a short count puts the machine down and stops dispensing, and only a two-step verified user can l... | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Plc/ICoordinateDataSource.cs` | `ICoordinateDataSource` | The coordinates behind the Data page's Axis tab (S2.4.4.6): the positions the machine measured for each point of each unit. | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Plc/IDispenserDataService.cs` | `IDispenserDataService` | The glue side of a dispenser, for the Data page's Glue and Health tabs (S2.4.4.4 Health & Early-warning, S2.4.4.5 Glue Weight). | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Plc/IMachineModeLink.cs` | `IMachineModeLink` | The PLC side of Config > Device Settings: the machine's run mode, its bypass switches and the stations held out for maintenance. | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Plc/IParameterValueSource.cs` | `IParameterValueSource` | Live values of the machine's critical parameters, by key name, for the Home page's Parameter Dashboard (Audio SW DFM v5.4 slide 43: "Follow AME definition on critical params"). | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Plc/IPlcDeviceService.cs` | `IPlcDeviceService` | One kind of third-party device the PLC drives over a serial link (dispensers, the weighing scale, vibration sensors), for its Manual tab. | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Plc/IPlcRecipeService.cs` | `IPlcRecipeService` | Writes the HMI's recipes into the PLC. | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Recipes/IConsumableStore.cs` | `IConsumableStore` | The valve, nozzle, glue and material each gantry is fitted with - what the planned-downtime procedures record and HIVE reports with every unit. | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Recipes/IMaintenanceStore.cs` | `IMaintenanceStore` | The maintenance items of this machine's fixtures, kept in the machine's configuration (S11.3: "update the item's information to the configuration file" after MES said true). | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Recipes/IPdataMappingService.cs` | `IPdataMappingService` | Backing store for the PDATA Mapping tab of the Setting page: the field catalogue, the saved machine profiles under PDATA\, and the query template written beside them. | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Recipes/IRecipeService.cs` | `IRecipeService` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Rms/IRmsSyncService.cs` | `IRmsSyncService` | RMS was reached but did not give a usable answer (SOP p.5). | Setting > RMS | N/A | N/A |
| `Nova.Abstractions/Services/Settings/IMachineContext.cs` | `IMachineContext` | The operation mode, device bypasses and maintenance stations the Device Settings tab edits, shared as a singleton. | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Settings/IMachineIdentityService.cs` | `IMachineIdentityService` | Identity of the machine this install is driving, read once from the machine profile at startup. | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Settings/IMachineSettingsService.cs` | `IMachineSettingsService` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Settings/IStationProfileService.cs` | `IStationProfileService` | Reads and writes the station profile, and supplies the option lists the Settings page's menus are built from. | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Ui/IDescriptionService.cs` | `IDescriptionService` | Per-language names for machine data that is not in the language files: the I/O points of Data\Config.csv (Description_English, Description_zh-CN, Description_vi columns, as Odyssey.Master_V3) and the spec limit parameters (Data... | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Ui/IDialogService.cs` | `IDialogService` | Frame-agnostic contract for modal dialogs (errors, info, confirmation). | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Ui/IFileDialogService.cs` | `IFileDialogService` | The Windows open and save file dialogs, so view models can ask for a path without referencing WPF. | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Ui/ILocalizationEditorService.cs` | `ILocalizationEditorService` | Reads and writes the translation files behind the Localization Editor screen. | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Ui/ILocalizationService.cs` | `ILocalizationService` | The application's dual-language service (English, Chinese, Vietnamese). | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Ui/INavigablePage.cs` | `INavigablePage` | Contract for any page that supports navigation lifecycle events. | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Ui/INavigationService.cs` | `INavigationService` | Frame-agnostic page navigation service contract. | N/A | N/A | N/A |
| `Nova.Abstractions/Services/Ui/UiLanguage.cs` | `UiLanguage` | The running ILocalizationService for code that shows text but is not handed the service - chart series names, the HIVE alarm pop-up. | N/A | N/A | N/A |

### 34.7 Nova.Alarm

| File Path | Class Name | Purpose | Related Screen | Related Backend | TwinCAT Usage |
|---|---|---|---|---|---|
| `Nova.Alarm/AlarmMonitor.cs` | `AlarmMonitor` | Listens to the PLC's alarm list and keeps the HMI's alarms up to date. | N/A | implements `IActiveAlarmService`, `IDisposable` | N/A |
| `Nova.Alarm/AlarmRecord.cs` | `AlarmRecord` | One alarm the HMI is tracking: what it is, when it started and when it ended. | N/A | N/A | N/A |
| `Nova.Alarm/AlarmTracker.cs` | `AlarmTracker` | Works out when alarms start and end, by comparing the PLC's alarm list with the list of alarms we are already tracking: in the PLC list, not in ours - the alarm has just started in our list, not in the PLC list - the alarm was ... | N/A | N/A | N/A |
| `Nova.Alarm/IPlcConnection.cs` | `IPlcConnection` | The one ADS connection to the PLC that the whole HMI shares - the Beckhoff library's TwincatCard, wrapped by Nova.Wpf.App's TwincatPlcConnection. | N/A | N/A | ADS directly |
| `Nova.Alarm/PlcAlarm.cs` | `PlcAlarm` | One entry of the PLC's alarm list, exactly as the PLC reports it (ST_Alarms in GVL_Alarm.fbAlarmManager.aAlarms). | N/A | N/A | N/A |
| `Nova.Alarm/PlcAlarmReader.cs` | `PlcAlarmReader` | Subscribes to the PLC's alarm list over ADS: GVL_Alarm.fbAlarmManager.aAlarms, which is an ARRAY[1..MAX_ALARMS] OF ST_Alarms. | N/A | implements `IDisposable` | ADS directly |
| `Nova.Alarm/PlcSubscriptions.cs` | `PlcSubscriptions` | Every live status the HMI shows from the PLC, as ADS notifications on the shared connection. | N/A | implements `IDisposable` | ADS directly |

### 34.8 Nova.Hive

| File Path | Class Name | Purpose | Related Screen | Related Backend | TwinCAT Usage |
|---|---|---|---|---|---|
| `Nova.Hive/Audits/AuditSession.cs` | `AuditSession` | An audit run in planned downtime: LAD (PD-11, slides 68-70), CCD repeatability testing (PD-13, slide 72; S3.4 V3.0) or dispensing pose calibration (PD-14, slide 74; S3.5 V3.0). | N/A | N/A | N/A |
| `Nova.Hive/Audits/NgStatistics.cs` | `NgStatistics` | "Machine down logic: 3x continuous or 5x discontinuous NG" (T6 V1, Option 1; DFM slide 32, error type P "Consecutive Error"). | N/A | implements `IDisposable` | N/A |
| `Nova.Hive/Audits/PlannedDowntimeProcedures.cs` | `PlannedDowntimeProcedures` | The procedures behind the planned-downtime codes that have one (Audio SW DFM v5.4 S1.4 and S3): the operator is walked through them before the HIVE state changes, and what they record is kept in the consumables file. | N/A | N/A | N/A |
| `Nova.Hive/Audits/RepeatabilityRun.cs` | `RepeatabilityRun` | The delta calculation of a CCD repeatability test (S3.4 PD-13 V3.0, "Delta calculation logic"), per gantry: 1st capture: only recorded, nothing is uploaded. 2nd capture: delta_x and delta_y = max(1st, 2nd) - min(1st, 2nd). n-th... | N/A | N/A | N/A |
| `Nova.Hive/Dialogs/AlarmPopup.xaml` | `AlarmPopup` | The layout of `AlarmPopup` | HIVE pop-ups | N/A | N/A |
| `Nova.Hive/Dialogs/AlarmPopup.xaml.cs` | `AlarmPopup` | The alarm pop-up of Audio SW DFM v5.4, slide 50. | HIVE pop-ups | N/A | N/A |
| `Nova.Hive/Dialogs/AlarmPopupHost.cs` | `AlarmPopupHost` | Opens the alarm pop-up when an alarm arrives (Audio SW DFM v5.4, slide 50): the pop-up appears, the GUI switches to the Alarm page behind it, and the pop-up stays there until the operator swipes a badge. | HIVE pop-ups | implements `IDisposable` | N/A |
| `Nova.Hive/Dialogs/BadgePrompt.cs` | `BadgePrompt` | IBadgePrompt over OperatorDialog: the badge is read by CardScan and checked against the access list before OK is enabled. | HIVE pop-ups | implements `IBadgePrompt` | N/A |
| `Nova.Hive/Dialogs/CardScan.cs` | `CardScan` | The input rules of Audio SW DFM v5.4 slide 37 for a badge (Operator_ID) or a scanned SN: it must come from the reader in one burst of at most 200 ms, its length must be nominal, and the Control key and the right mouse button ar... | HIVE pop-ups | N/A | N/A |
| `Nova.Hive/Dialogs/ChoiceDialog.xaml` | `ChoiceDialog` | The layout of `ChoiceDialog` | HIVE pop-ups | N/A | N/A |
| `Nova.Hive/Dialogs/ChoiceDialog.xaml.cs` | `ChoiceDialog` | Picks one option from a closed list, e.g. | HIVE pop-ups | N/A | N/A |
| `Nova.Hive/Dialogs/HiveStateDialog.xaml` | `HiveStateDialog` | The layout of `HiveStateDialog` | HIVE pop-ups | N/A | N/A |
| `Nova.Hive/Dialogs/HiveStateDialog.xaml.cs` | `HiveStateDialog` | The state options the HIVE chip opens - Audio SW DFM v5.4, slide 49. | HIVE pop-ups | N/A | N/A |
| `Nova.Hive/Dialogs/HiveStatePrompt.cs` | `HiveStatePrompt` | The HIVE chip's pop-ups: the state options of Audio SW DFM v5.4 slide 49, the planned downtime reasons behind them, and the badge dialog that has to come last - "Changing state requires OSS re-badge in before applying state cha... | HIVE pop-ups | implements `IHiveStatePrompt`, `IDisposable` | N/A |
| `Nova.Hive/Dialogs/ManualDowntimeDialog.xaml` | `ManualDowntimeDialog` | The layout of `ManualDowntimeDialog` | HIVE pop-ups | N/A | N/A |
| `Nova.Hive/Dialogs/ManualDowntimeDialog.xaml.cs` | `ManualDowntimeDialog` | Audio SW DFM v5.6 page 62 Manual Downtime wizard: Error Type -> Error Sub-type -> Component -> Sub-component -> Error Index (01-99) -> Optional Repair Action. | HIVE pop-ups | N/A | N/A |
| `Nova.Hive/Dialogs/OperatorDialog.xaml` | `OperatorDialog` | The layout of `OperatorDialog` | HIVE pop-ups | N/A | N/A |
| `Nova.Hive/Dialogs/OperatorDialog.xaml.cs` | `OperatorDialog` | The card-scan window of Audio SW DFM v5.4, slide 50. | HIVE pop-ups | N/A | N/A |
| `Nova.Hive/Dialogs/PlannedDowntimeDialog.xaml` | `PlannedDowntimeDialog` | The layout of `PlannedDowntimeDialog` | HIVE pop-ups | N/A | N/A |
| `Nova.Hive/Dialogs/PlannedDowntimeDialog.xaml.cs` | `PlannedDowntimeDialog` | The planned downtime reasons the operator picks from (slide 49). | HIVE pop-ups | N/A | N/A |
| `Nova.Hive/Dialogs/ProcedureDialog.xaml` | `ProcedureDialog` | The layout of `ProcedureDialog` | HIVE pop-ups | N/A | N/A |
| `Nova.Hive/Dialogs/ProcedureDialog.xaml.cs` | `ProcedureDialog` | The pop-up of a planned-downtime procedure that records a physical SN: operator badge, old SN as recorded, new SN from the scanner (slide 37: 200 ms, nominal length, no Control key or right mouse button). | HIVE pop-ups | N/A | N/A |
| `Nova.Hive/Gateway/HiveClient.cs` | `HiveClient` | Sends payloads to the HIVE gateway and writes the HIVE log. | N/A | implements `IDisposable` | N/A |
| `Nova.Hive/Gateway/HiveLinkStatus.cs` | `HiveLinkStatus` | Whether the HIVE gateway can be reached, for the station card's link row (Audio SW DFM v5.4 slide 43). | N/A | implements `IServiceLinkStatus`, `IDisposable` | N/A |
| `Nova.Hive/Gateway/HivePayload.cs` | `HivePayload` | Builds the JSON that is posted to the HIVE gateway (HIVE PayloadSpec 5.6 and Audio SW DFM v5.4, "Machine State Payload Definition"). | N/A | N/A | N/A |
| `Nova.Hive/Gateway/HiveUnitData.cs` | `HiveUnitData` | One finished unit, which becomes one machine_data payload (HIVE PayloadSpec 5.6 MACHINEDATA and Audio SW DFM v5.4 S1.2). | N/A | N/A | N/A |
| `Nova.Hive/Gateway/LatestHiveStateFile.cs` | `LatestHiveStateFile` | Keeps the last HIVE state in C:\Hive\LatestHiveState.ini, as the sequence logic document asks. | N/A | N/A | N/A |
| `Nova.Hive/Plc/PlcMachineStateReader.cs` | `PlcMachineStateReader` | The PLC's machine state, reported whenever it changes. | N/A | implements `IDisposable` | Subscribes |
| `Nova.Hive/Plc/PlcSequenceFlags.cs` | `PlcSequenceFlags` | The PLC BOOLs about each sub-sequence (symbol map section Sequences): taken out of production, and manual workaround active. | N/A | implements `IDisposable` | Subscribes |
| `Nova.Hive/Plc/PlcUnitReader.cs` | `PlcUnitReader` | Tells HIVE when a unit enters the machine (Audio SW DFM v5.4, slides 7 and 8: HIVE is Running while units are being processed and goes to Idle 90 s after the last one). | N/A | implements `IDisposable` | Subscribes |
| `Nova.Hive/State/HiveControl.cs` | `HiveControl` | IHiveControl over the running HiveService: the HIVE Control tab switches sending on and off, and the 24-hour dry run function module. | N/A | implements `IHiveControl`, `IDisposable` | N/A |
| `Nova.Hive/State/HiveErrorCodeCatalog.cs` | `HiveErrorCodeCatalog` | IErrorCodeCatalog over HiveErrorCodes: the Alarm page shows the code and error type HIVE was given, and the machine's own text as detail. | N/A | implements `IErrorCodeCatalog` | N/A |
| `Nova.Hive/State/HiveErrorCodes.cs` | `HiveErrorCodes` | Maps a PLC alarm code to the HIVE error code, message and detail. | N/A | N/A | N/A |
| `Nova.Hive/State/HiveLogStateHistory.cs` | `HiveLogStateHistory` | The HIVE state changes, read back from the HIVE log that HiveClient writes - one file a day under MachineState, one line per payload. | N/A | implements `IHiveStateHistory` | N/A |
| `Nova.Hive/State/HiveSequenceTracker.cs` | `HiveSequenceTracker` | Machine State by Sequence (Audio SW DFM v5.6 pp.12-13): the HIVE state of each sub-sequence, and which of them the machine runs without ("degraded"). | N/A | N/A | N/A |
| `Nova.Hive/State/HiveService.cs` | `HiveService` | Puts the HIVE pieces together: alarms from the PLC decide the machine state, and every state change is sent to the gateway and remembered in LatestHiveState.ini. | N/A | implements `IDisposable` | Subscribes |
| `Nova.Hive/State/HiveSettings.cs` | `HiveSettings` | Everything HIVE reporting needs to know about this machine. | N/A | N/A | N/A |
| `Nova.Hive/State/HiveStateMachine.cs` | `HiveStateMachine` | One HIVE state change, which becomes one machine_state payload. | N/A | N/A | N/A |
| `Nova.Hive/State/HiveText.cs` | `HiveText` | Dual language for text the HIVE dialogs set from code. | N/A | N/A | N/A |
| `Nova.Hive/State/ManualDowntimeCatalog.cs` | `JsonManualDowntimeReasonProvider` | Reads custom hierarchical manual downtime definitions from Data\Settings\ManualDowntimeReasons.json. | N/A | implements `IManualDowntimeReasonProvider` | N/A |

### 34.9 Nova.RemoteQualification

| File Path | Class Name | Purpose | Related Screen | Related Backend | TwinCAT Usage |
|---|---|---|---|---|---|
| `Nova.RemoteQualification/DryRun.cs` | `DryRun` | The 24-hour dry run. Switched on and off on the Setting page, HIVE Control tab. | N/A | N/A | N/A |
| `Nova.RemoteQualification/QualificationDlls.cs` | `QualificationDlls` | Calls the two DLLs of ICT. | N/A | N/A | N/A |
| `Nova.RemoteQualification/QualificationLog.cs` | `QualificationLog` | Writes the log that is sent to ICT. | N/A | N/A | N/A |

### 34.10 Nova.ViewModels

| File Path | Class Name | Purpose | Related Screen | Related Backend | TwinCAT Usage |
|---|---|---|---|---|---|
| `Nova.ViewModels/Audio/AudioChartPalette.cs` | `AudioChartPalette` | The Audio SW DFM v5.4 colours, as Skia paints for the LiveCharts series the Audio pages build. | N/A | N/A | N/A |
| `Nova.ViewModels/Auth/LoginViewModel.cs` | `LoginViewModel` | The login pop-up - Audio SW DFM v5.4 slide 44, and the two-step verification on slide 45. | Login | `IAccessControlService`, `IAppSession`, `IAccessLog` | N/A |
| `Nova.ViewModels/Common/AccessBypass.cs` | `AccessBypass` | Temporary commissioning switch: while set, the Config and Settings pages behave as if a Level 3 operator were signed in, whether anyone is signed in or not. | N/A | N/A | N/A |
| `Nova.ViewModels/Common/IActivatableTab.cs` | `IActivatableTab` | A tab that does work only while it is on screen - following the live status of the devices it shows, for one. | N/A | N/A | N/A |
| `Nova.ViewModels/Common/IEditableTab.cs` | `IEditableTab` | A tab whose grid is locked until Edit is pressed and unlocked again by Save. | N/A | N/A | N/A |
| `Nova.ViewModels/Common/PageViewModel.cs` | `PageViewModel` | Base class for all navigable screen page ViewModels. | N/A | implements `INavigablePage` | N/A |
| `Nova.ViewModels/Common/ShowLoginMessage.cs` | `ShowLoginMessage` | Asks the window to swap to the login screen. | N/A | N/A | N/A |
| `Nova.ViewModels/Common/TabItemViewModel.cs` | `TabItemViewModel` | A view model that hosts tabs. | N/A | N/A | N/A |
| `Nova.ViewModels/Common/ViewModelBase.cs` | `ViewModelBase` | Base ViewModel class incorporating INotifyPropertyChanged support and IDisposable cleanup. | N/A | implements `IDisposable` | N/A |
| `Nova.ViewModels/Pages/Alarm/AudioAlarmViewModel.cs` | `AudioAlarmViewModel` | The Alarm page - Audio SW DFM v5.4 slide 56. | Alarm | `IAppSession`, `IAlarmLogRepository`, `ICsvExportService`, `IDialogService`, `IErrorCodeCatalog` | N/A |
| `Nova.ViewModels/Pages/Config/AudioConfigViewModel.cs` | `AudioConfigViewModel` | The Config page - Audio SW DFM v5.4 slide 58. | N/A | `IAppSession`, `IMachineSettingsService`, `IDialogService` | N/A |
| `Nova.ViewModels/Pages/Config/Calibration/CalibrationDeviceViewModel.cs` | `CalibrationDeviceViewModel` | The Camera and Robot tabs of the Config page's Calibration section (V3's CalibrationCameraView / CalibrationRobotView): the devices a calibration needs, CCD cameras or robots, and whether each is connected right now. | Config > Calibration | `IConnectionStatusService`, `IRobotIOService` | N/A |
| `Nova.ViewModels/Pages/Config/Calibration/CalibrationViewModel.cs` | `CalibrationViewModel` | The Config page's Calibration section: the manual-mode switch and the tabs. | Config > Calibration | `IDialogService`, `IEnumerable`, `IMachineOrchestrator`, `IConnectionStatusService`, `IRobotIOService` | N/A |
| `Nova.ViewModels/Pages/Config/ConfigSection.cs` | `ConfigSection` | One section of the Config page's "Machine Configs" area (Audio SW DFM v5.4 slide 58), together with the access level it takes to edit it. | N/A | N/A | N/A |
| `Nova.ViewModels/Pages/Config/Description/ConfigDescriptionTabViewModel.cs` | `ConfigDescriptionTabViewModel` | Setting page > Config Description (as Odyssey.Master_V3): the names the I/O Diagnostics tab shows for each input and output, and the Config page's Spec Limits panel for each parameter, in English, Chinese and Vietnamese. | Setting > Config Description | `IDescriptionService`, `ILocalizationService`, `IDialogService` | N/A |
| `Nova.ViewModels/Pages/Config/Localization/LocalizationEditorTabViewModel.cs` | `LocalizationEditorTabViewModel` | Setting page > Localization Editor: the English, Chinese and Vietnamese wording of every string on screen, maintained on the machine without Visual Studio. | Setting > Localization | `ILocalizationEditorService`, `ILocalizationService`, `IDialogService` | N/A |
| `Nova.ViewModels/Pages/Config/MachineConfigs/AeLimitRow.cs` | `AeLimitRow` | One AE-limit parameter row: name + editable min/max/unit (blank shows as "—"). | Config > Machine Configs | N/A | N/A |
| `Nova.ViewModels/Pages/Config/MachineConfigs/AeLimitsViewModel.cs` | `AeLimitsViewModel` | An AE-limits parameter table (Production / CPK / GRR sub-tab of SFC & PDCA Settings): searchable + paginated grid of AeLimitRow with Edit/Save. | Config > Machine Configs | `IMachineSettingsService`, `IDialogService`, `ICsvExportService` | N/A |
| `Nova.ViewModels/Pages/Config/MachineConfigs/AxisConfigurationRow.cs` | `AxisConfigurationRow` | One axis in the Axis Parameters table (V3 Axis_Settings grid / Axis_Parameters.xml: Card_ID, Axis_ID, Axis_Name, Pitch (mm), Pulses/mm, PPR, Homing Acc/DeAcc/Speed). | Config > Machine Configs | N/A | N/A |
| `Nova.ViewModels/Pages/Config/MachineConfigs/AxisConfigurationViewModel.cs` | `AxisConfigurationViewModel` | "Axis Parameter Settings" tab — hosts three sub-tabs: the axis-parameter table, the TCP/IP connection grid, and the Serial Comm connection grid. | Config > Machine Configs | `IMachineSettingsService`, `IDialogService` | N/A |
| `Nova.ViewModels/Pages/Config/MachineConfigs/ConnectionGridViewModel.cs` | `ConnectionGridViewModel` | A connection-details grid (one per TCP/IP or Serial Comm sub-tab): a table of ConnectionRow with Edit/Save. | Config > Machine Configs | `IMachineSettingsService`, `IDialogService` | N/A |
| `Nova.ViewModels/Pages/Config/MachineConfigs/ConnectionRow.cs` | `ConnectionRow` | One device row in a connection grid (TCP: Name/IP/Port; Serial: Name/COM/Baud). | Config > Machine Configs | N/A | N/A |
| `Nova.ViewModels/Pages/Config/MachineConfigs/DeviceSettingsViewModel.cs` | `DeviceSettingsViewModel` | "Device Settings" tab: machine mode selector (System Settings), bypass toggles and the maintenance stations. | Config > Machine Configs | `IMachineContext`, `IMachineOrchestrator`, `IDialogService`, `IMachineModeLink` | N/A |
| `Nova.ViewModels/Pages/Config/MachineConfigs/DigitalIoViewModel.cs` | `DigitalIoViewModel` | I/O Diagnostics > Digital I/O — live input indicators and forceable outputs, each with its own name search. | Config > Machine Configs | `IDigitalIOService` | N/A |
| `Nova.ViewModels/Pages/Config/MachineConfigs/SettingsGroupViewModel.cs` | `SettingsGroupViewModel` | A top-level Settings tab that itself hosts nested tabs (mirrors the V3 form, where e.g. "Device Settings" and "Calibration" contain their own tab controls). | Config > Machine Configs | N/A | N/A |
| `Nova.ViewModels/Pages/Config/MachineConfigs/SettingsViewModel.cs` | `SettingsViewModel` | The machine's configuration tree, hosted in the Config page's "Machine Configs" area. | Config > Machine Configs | `IDialogService`, `IMachineSettingsService`, `IDigitalIOService`, `IMachineContext`, `IMachineOrchestrator`, … | N/A |
| `Nova.ViewModels/Pages/Config/Recipe/CNCRecipeViewModel.cs` | `CNCRecipeViewModel` | The Setting page's CNC tab, "Jog & Teach" view (it was the Recipe page's CNC tab; hosted by Nova.ViewModels.Pages.Audio.CncTabViewModel). | Config > Recipe | `IRecipeService`, `IDialogService`, `IAxisService`, `IAxisMonitorService`, `IPlcRecipeService`, … | N/A |
| `Nova.ViewModels/Pages/Config/Recipe/CncAxisItem.cs` | `CncAxisItem` | One axis of the selected CNC channel on the CNC recipe tab: the servo it is mapped to and its live position. | Config > Recipe | N/A | N/A |
| `Nova.ViewModels/Pages/Config/Recipe/CncInspectionViewModels.cs` | `CncPostInspectionViewModel` | The CNC tab's "Post-Inspection" view: X2 / Z2 jog, teach and positions. | Config > Recipe | `IRecipeService`, `IDialogService`, `IAxisService`, `IAxisMonitorService`, `IPlcRecipeService`, … | N/A |
| `Nova.ViewModels/Pages/Config/Recipe/DynamicGridRow.cs` | `DynamicGridRow` | A schema-driven dynamic table row supporting arbitrary columns, dynamic property descriptors, per-column numeric validation, and row identifier / spare-row detection. | Config > Recipe | implements `INotifyDataErrorInfo`, `ICustomTypeDescriptor` | N/A |
| `Nova.ViewModels/Pages/Config/Recipe/GantryPositionRow.cs` | `GantryPositionRow` | One taught position in the Gantry recipe table (V3 dgv_PickGantry / *Receipe_Param.csv: Position, then X/Y/Z each with Vel, Acc and De-Acc). | Config > Recipe | implements `INotifyDataErrorInfo` | N/A |
| `Nova.ViewModels/Pages/Config/Recipe/GantryRecipeViewModel.cs` | `GantryRecipeViewModel` | "Gantry" tab of the Recipe screen. | Config > Recipe | `IRecipeService`, `IDialogService`, `IAxisService`, `IAxisMonitorService`, `ILoadCellMonitorService`, … | N/A |
| `Nova.ViewModels/Pages/Config/Recipe/LoadCellItem.cs` | `LoadCellItem` | One loadcell readout shown on the Gantry recipe tab (value in kg). | Config > Recipe | N/A | N/A |
| `Nova.ViewModels/Pages/Config/Recipe/RecipeViewModel.cs` | `RecipeViewModel` | Taught gantry positions and robot values, hosted in the Config page's "Machine Configs" area. | Config > Recipe | `IRecipeService`, `IDialogService`, `IAxisService`, `IAxisMonitorService`, `ILoadCellMonitorService`, … | N/A |
| `Nova.ViewModels/Pages/Config/Recipe/RobotPointRow.cs` | `RobotPointRow` | One parameter in the Robot recipe point table (V3 dgv_Robot / RoboReceipe_Param.csv: PointName, Value). | Config > Recipe | implements `INotifyDataErrorInfo` | N/A |
| `Nova.ViewModels/Pages/Config/Recipe/RobotRecipeViewModel.cs` | `RobotRecipeViewModel` | "Robot" tab of the Recipe screen (V3 RecipieForm robot side, dgv_Robot). | Config > Recipe | `IRecipeService`, `IDialogService`, `IPlcRecipeService` | N/A |
| `Nova.ViewModels/Pages/Data/AudioDataViewModel.Axis.cs` | `AudioDataViewModel` | The I/O, Tossing and Yield tabs (slides 59 and 60, S2.4.4.3), the unit table and the summary column. | Data | `IAppSession`, `IProductionRepository`, `ICsvExportService`, `IDialogService`, `IDispenserDataService`, … | N/A |
| `Nova.ViewModels/Pages/Data/AudioDataViewModel.Glue.cs` | `AudioDataViewModel` | No summary comment in the code; the name is the only description | Data | N/A | N/A |
| `Nova.ViewModels/Pages/Data/AudioDataViewModel.Health.cs` | `AudioDataViewModel` | No summary comment in the code; the name is the only description | Data | N/A | N/A |
| `Nova.ViewModels/Pages/Data/AudioDataViewModel.Production.cs` | `AudioDataViewModel` | No summary comment in the code; the name is the only description | Data | N/A | N/A |
| `Nova.ViewModels/Pages/Data/AudioDataViewModel.cs` | `AudioDataViewModel` | No summary comment in the code; the name is the only description | Data | N/A | N/A |
| `Nova.ViewModels/Pages/Data/DataPageRows.cs` | `GlueCartridgeRow` | One gantry's glue cartridge on the Health tab (S2.4.4.4 section 2.1): what has been used since the glue change, what is left, and how that stands against the low-glue thresholds. | Data | N/A | N/A |
| `Nova.ViewModels/Pages/Home/AudioHomeViewModel.Dashboard.cs` | `AudioHomeViewModel` | The four dashboard panels of slide 43: State Changes, Error Statistics, I/O Summary and the Parameter Dashboard. | Home | `IAppSession`, `IMachineOrchestrator`, `IStationProfileService`, `IConnectionStatusService`, `ILogFolderService`, … | N/A |
| `Nova.ViewModels/Pages/Home/AudioHomeViewModel.Sensors.cs` | `SensorGroupRow` | One location's sensors on the sensor dashboard. | Home | N/A | N/A |
| `Nova.ViewModels/Pages/Home/AudioHomeViewModel.cs` | `AudioHomeViewModel` | No summary comment in the code; the name is the only description | Home | N/A | N/A |
| `Nova.ViewModels/Pages/Manual/Axis/AxisControlViewModel.cs` | `AxisControlViewModel` | ViewModel backing the "Axis" tab of the Manual screen. | Setting > Manual | `IAxisService`, `IAxisMonitorService`, `IDialogService`, `IMachineSettingsService` | N/A |
| `Nova.ViewModels/Pages/Manual/Axis/AxisParameterDetail.cs` | `AxisParameterDetail` | One read-only parameter of the selected axis, shown on the Manual screen so the operator can see what the axis is configured with without leaving for Settings > Axis Parameters. | Setting > Manual | N/A | N/A |
| `Nova.ViewModels/Pages/Manual/Axis/AxisStatusItem.cs` | `AxisStatusItem` | A single live status flag for the selected axis (e.g. "Axis enable", "Positive limit"). | Setting > Manual | N/A | N/A |
| `Nova.ViewModels/Pages/Manual/Camera/CameraConsoleLine.cs` | `CameraConsoleLine` | One line in the camera "Received Response" console. | Setting > Manual | N/A | N/A |
| `Nova.ViewModels/Pages/Manual/Camera/CameraControlViewModel.cs` | `CameraControlViewModel` | ViewModel backing the "Camera" tab of the Manual screen — a TCP camera/CCD console mirroring the V3 flow (select CCD, connect, edit the outbound command, trigger a capture, watch the response). | Setting > Manual | `ICommDeviceService`, `IConnectionStatusService` | N/A |
| `Nova.ViewModels/Pages/Manual/Camera/CcdDeviceViewModel.cs` | `CcdDeviceViewModel` | A selectable CCD/camera device: its logical name, sensor model, and TCP transport. | Setting > Manual | `INetworkProtocol` | N/A |
| `Nova.ViewModels/Pages/Manual/ConsoleDevices/ConsoleDeviceItem.cs` | `ConsoleDeviceItem` | A selectable entry for a console-style device tab (Scanner / SFC & PDCA). | Setting > Manual | N/A | N/A |
| `Nova.ViewModels/Pages/Manual/ConsoleDevices/ConsoleDeviceViewModel.cs` | `ConsoleDeviceViewModel` | Shared shell for the console-style Manual device tabs (Scanner, CCD, SFC & PDCA): a device selector + live connection status, a "Send Command" editor, a "Received Response" console and Connect / Trigger / Disconnect actions. | Setting > Manual | implements `IActivatableTab` | N/A |
| `Nova.ViewModels/Pages/Manual/ConsoleDevices/ScannerControlViewModel.cs` | `ScannerControlViewModel` | "Scanner" tab — a TCP barcode/2D scanner console (V3: cmbScanner + connect / trigger / disconnect + txtScannerSend / txtScannerReciv). | Setting > Manual | `ICommDeviceService`, `IConnectionStatusService` | N/A |
| `Nova.ViewModels/Pages/Manual/ConsoleDevices/SfcPdcaControlViewModel.cs` | `SfcPdcaControlViewModel` | "SFC & PDCA" tab — the SFC/PDCA server link (V3: ObjectList.SFC connect / trigger / disconnect + connection status). | Setting > Manual | `ICommDeviceService`, `IConnectionStatusService` | N/A |
| `Nova.ViewModels/Pages/Manual/Cylinder/CylinderControlViewModel.cs` | `CylinderControlViewModel` | ViewModel backing the "Cylinder" tab of the Manual screen — a data-driven pneumatic state board. | Setting > Manual | `ICylinderService`, `IDigitalIOService` | N/A |
| `Nova.ViewModels/Pages/Manual/Cylinder/CylinderItemViewModel.cs` | `CylinderItemViewModel` | One pneumatic cylinder on the Manual "Cylinder" board, backed by an ICylinder. | Setting > Manual | `ICylinder` | N/A |
| `Nova.ViewModels/Pages/Manual/Cylinder/CylinderSensor.cs` | `CylinderSensor` | One reed-switch input on a cylinder (Work or Home side): its digital-input address and live state. | Setting > Manual | N/A | N/A |
| `Nova.ViewModels/Pages/Manual/ManualViewModel.cs` | `ManualViewModel` | The manual-operation GUI, hosted in the Setting page's Manual tab. | Setting > Manual | `IAxisService`, `IAxisMonitorService`, `IStepperService`, `IDigitalIOService`, `ICylinderService`, … | N/A |
| `Nova.ViewModels/Pages/Manual/Robot/RobotControlViewModel.cs` | `RobotControlViewModel` | "Robot" tab of the Manual screen: the selected robot's connection and its EtherCAT I/O, from IRobotIOService - not the machine's digital IO, which does not include it. | Setting > Manual | `IRobotIOService` | N/A |
| `Nova.ViewModels/Pages/Manual/Robot/RobotSignal.cs` | `RobotSignal` | One robot I/O point. A Bool renders IsOn - a read-only indicator for an input, a toggle switch for an output; a Byte or Word renders Value, read only. | Setting > Manual | N/A | N/A |
| `Nova.ViewModels/Pages/Manual/Stepper/StepperControlViewModel.cs` | `StepperControlViewModel` | ViewModel backing the "Stepper" tab of the Manual screen: motor select, an Enable switch (the PLC's HMI enable, without which it takes no jog), Forward/Reverse/Stop, and the stepper's status (drive ready, enabled, running, dire... | Setting > Manual | `IStepperService`, `IAxisMonitorService`, `IDialogService` | N/A |
| `Nova.ViewModels/Pages/Manual/ThirdParty/PlcDevicePanelViewModel.cs` | `PlcDevicePanelViewModel` | The Manual tab of one kind of third-party device the PLC drives (dispenser, weighing scale, vibration sensor). | Setting > Manual | implements `IActivatableTab` | N/A |
| `Nova.ViewModels/Pages/Manual/ThirdParty/ThirdPartyDeviceViewModels.cs` | `DispenserControlViewModel` | Manual > Dispenser: the two-component glue dispensers (SV series, RS-232), one per station. | Setting > Manual | `IPlcDeviceService`, `IDialogService` | N/A |
| `Nova.ViewModels/Pages/Manual/Vacuum/VacuumControlViewModel.cs` | `VacuumControlViewModel` | ViewModel backing the "Vacuum" tab of the Manual screen. | Setting > Manual | `IVacuumService`, `IDigitalIOService` | N/A |
| `Nova.ViewModels/Pages/Manual/Vacuum/VacuumUnitViewModel.cs` | `VacuumUnitViewModel` | A single vacuum unit on the Manual "Vacuum" tab, backed by an IVacuum. | Setting > Manual | `IVacuum` | N/A |
| `Nova.ViewModels/Pages/Setting/AudioSettingsViewModel.cs` | `AudioSettingsViewModel` | The Setting page - Audio SW DFM v5.4 slides 62 to 64. | Setting | `IAppSession`, `IStationProfileService`, `IMachineIdentityService`, `IDialogService`, `IAccessControlAdmin`, … | N/A |
| `Nova.ViewModels/Pages/Setting/Tabs/AccessControlTabViewModel.cs` | `AccessControlTabViewModel` | The Access Control tab of the Setting page - Access Control V5.1, S1.2.2 (the "Access Control with MES" switch) and S1.2.3 (the local access list: Import CSV, Edit, Save at Level 3). | Setting | `IAccessControlAdmin`, `IAccessControlService`, `IFileDialogService`, `IDialogService`, `IAppSession`, … | N/A |
| `Nova.ViewModels/Pages/Setting/Tabs/Cnc/CncChannelViewModel.cs` | `CncChannelViewModel` | The Setting page's CNC tab, channel part, for the selected channel: the mode drop-down, each axis's own enable switch, the selected axis's Move (machine in Manual), Stop and Clear Error, feed override, program path, jog with it... | Setting > CNC | `ICncChannelService`, `IDialogService`, `IMachineOrchestrator` | N/A |
| `Nova.ViewModels/Pages/Setting/Tabs/Cnc/CncRows.cs` | `CncStatusChip` | One chip of the CNC tab's Device Status card: grey off, green on, red on for an alarm. | Setting > CNC | N/A | N/A |
| `Nova.ViewModels/Pages/Setting/Tabs/Cnc/CncTabViewModel.cs` | `CncTabViewModel` | The Setting page's CNC tab, beside Manual: the PLC's CNC channel interface (GVL_Channel_Interface) for the two dispensing stations. | Setting > CNC | `ICncChannelService`, `IDialogService`, `IMachineOrchestrator`, `IRecipeService` | N/A |
| `Nova.ViewModels/Pages/Setting/Tabs/DoorLockTabViewModel.cs` | `DoorLockTabViewModel` | The Door Lock tab of the Setting page: one Lock / Unlock pair for each door lock output of Data\Config.csv (the points whose name has "Dr_Switch": the Station 1 / 2 front and rear doors and the left and right doors). | Setting | `IDigitalIOService`, `IDialogService`, `IAppSession`, `IAccessLog` | N/A |
| `Nova.ViewModels/Pages/Setting/Tabs/EarlyWarningTabViewModel.cs` | `EarlyWarningTabViewModel` | The Early Warning tab of the Setting page (S17 Early Warning For Identifying Common Defect Factors X3, the "Test" page). | Setting | `IEarlyWarning`, `IDialogService`, `IAppSession`, `IAccessLog` | N/A |
| `Nova.ViewModels/Pages/Setting/Tabs/HashKeyTabViewModel.cs` | `HashKeyTabViewModel` | The hash key page of PD-15 "Uploaded Hash Keys to MES" (Audio SW DFM v5.4 slides 78-90, S3.6). | Setting | `IHashKeyService`, `IMesClient`, `IBadgePrompt`, `IFileDialogService`, `IDialogService`, … | N/A |
| `Nova.ViewModels/Pages/Setting/Tabs/HiveControlTabViewModel.cs` | `HiveControlTabViewModel` | The HIVE Control tab of the Setting page (S2.4 Extra Log for HIVE Remote Qualification, page 5): Disable HIVE and the 24-hour dry run function module. | Setting | `IHiveControl`, `IBadgePrompt`, `IDialogService`, `IAppSession`, `IAccessLog` | N/A |
| `Nova.ViewModels/Pages/Setting/Tabs/LogContentViewModel.cs` | `LogContentViewModel` | The Setting page's Log tab: the Homing and reset buttons on top, then the running log in one panel and the alarms standing right now in the other, so an operator driving the station by hand sees what the machine just did and wh... | Setting | `IRunningLogService`, `IActiveAlarmService` | N/A |
| `Nova.ViewModels/Pages/Setting/Tabs/LogTabViewModel.cs` | `LogTabViewModel` | The Setting page's Log tab, the last one: the Homing and reset buttons, the running log and the alarms standing now. | Setting | N/A | N/A |
| `Nova.ViewModels/Pages/Setting/Tabs/MaintenanceChecklistTabViewModel.cs` | `MaintenanceChecklistTabViewModel` | Separate Setting tab for the Maintenance Checker workflow (Activity D): Daily (24h), Weekly (168h), and Monthly (720h) checklists, hourly 9 AM reminders, automatic parameter collection with manual fallback, validation, local pe... | Setting | `IMaintenanceChecklistService`, `IMaintenanceChecklistStore`, `IDialogService`, `IAppSession`, `IAccessLog`, … | N/A |
| `Nova.ViewModels/Pages/Setting/Tabs/MaintenanceTabViewModel.cs` | `MaintenanceTabViewModel` | The Maintenance tab of the Setting page (S11.3 Maintenance Tracking V1.2, S11.3.2 "for Others": dispensing machines track their front and rear gantry). | Setting | `IMaintenanceStore`, `IMesClient`, `IHiveControl`, `ICsvExportService`, `IDialogService`, … | N/A |
| `Nova.ViewModels/Pages/Setting/Tabs/ManualTabViewModel.cs` | `ManualTabViewModel` | The Setting page's Manual tab: the manual-operation GUI (the Manual screens' device tabs). | Setting | `IHomingService`, `IMachineOrchestrator`, `IDialogService`, `IAppSession`, `IAccessLog` | N/A |
| `Nova.ViewModels/Pages/Setting/Tabs/PdataFieldItem.cs` | `PdataFieldItem` | One checkable row of the PDATA field picker. | Setting | N/A | N/A |
| `Nova.ViewModels/Pages/Setting/Tabs/PdataMappingTabViewModel.cs` | `PdataMappingTabViewModel` | The PDATA Mapping tab of the Setting page: pick PDATA fields on the left, set their limits in the grid on the right, and save the result as a machine profile (PDATA\{machine}.json). | Setting | `IPdataMappingService`, `IDialogService`, `IAppSession`, `IAccessLog` | N/A |
| `Nova.ViewModels/Pages/Setting/Tabs/PdataRow.cs` | `PdataRow` | One selected PDATA field in the grid. | Setting | implements `IDataErrorInfo` | N/A |
| `Nova.ViewModels/Pages/Setting/Tabs/PictureQtyTabViewModel.cs` | `PictureQtyTabViewModel` | The Picture Qty. Check tab of the Setting page (T5 Audio Picture Upload Quantity Check, X7). | Setting | `IPictureQuantityCheck`, `IBadgePrompt`, `IDialogService`, `IAppSession`, `IAccessLog` | N/A |
| `Nova.ViewModels/Pages/Setting/Tabs/RmsTabViewModel.cs` | `RmsTabViewModel` | The RMS tab (RMS Implementation SOP 2026-06-23; DFM v5.6 pp.46-49): the Level 3 switch for the recipe download, where RMS and its files are, what is installed, and the install log. | Setting | `IRmsSyncService`, `IRmsSettingsStore`, `IRmsLog`, `IHiveControl`, `IMachineOrchestrator`, … | N/A |
| `Nova.ViewModels/Pages/Setting/Tabs/RunningLogViewModel.cs` | `RunningLogViewModel` | Live running log, newest first - shown in the Setting page's Manual tab beside the manual-operation GUI. | Setting | `IRunningLogService` | N/A |
| `Nova.ViewModels/Pages/Setting/Tabs/SettingsTabBase.cs` | `SettingsTabBase` | One tab of the Setting page. | Setting | N/A | N/A |
| `Nova.ViewModels/Pages/Setting/Tabs/ValveModelTabViewModel.cs` | `ValveModelTabViewModel` | The Valve model tab of the Setting page (S3.1 PD-04 Valve Change, page 5): the valve model of each gantry, which the valve change checks the scanned SN against. | Setting | `IConsumableStore`, `IDialogService`, `IAppSession`, `IAccessLog` | N/A |
| `Nova.ViewModels/Pages/Shared/AudioPageViewModel.cs` | `AudioPageViewModel` | Base for the six pages the Audio/Home indicator bar opens. | N/A | N/A | N/A |
| `Nova.ViewModels/Pages/Shared/AudioRows.cs` | `LinkStatusRow` | One connection indicator under the Home page station card - the sensor and service links the DFM draws as "HIVE Connected / MES Connected / PDCA Disconnected" (slide 43). | N/A | N/A | N/A |
| `Nova.ViewModels/Pages/Vision/AudioVisionViewModel.cs` | `AudioVisionViewModel` | The Vision page - Audio SW DFM v5.4 slide 61. | Vision | `IAppSession`, `ICcdImageSource` | N/A |
| `Nova.ViewModels/Shells/AudioNavItem.cs` | `AudioNavItem` | One of the six menu buttons on the left of the indicator bar (Audio SW DFM v5.4 slide 42), and the rules that decide which of its four artwork states shows. | Shell | N/A | N/A |
| `Nova.ViewModels/Shells/AudioShellViewModel.cs` | `AudioShellViewModel` | The Audio/Home indicator bar and the page host beneath it - Audio SW DFM v5.4 slide 42 ("Indicator Bar Formatting and Alignment") and slide 39 ("Indicator Legend"). | Shell | `INavigationService`, `IAppSession`, `IMachineOrchestrator`, `IStationProfileService`, `IDialogService`, … | N/A |
| `Nova.ViewModels/Shells/AuthShellViewModel.cs` | `AuthShellViewModel` | No summary comment in the code; the name is the only description | Shell | N/A | N/A |
| `Nova.ViewModels/Shells/MainWindowViewModel.cs` | `MainWindowViewModel` | No summary comment in the code; the name is the only description | Shell | `IAppSession`, `INavigationService`, `IStationProfileService`, `IHomingService` | N/A |

### 34.11 Nova.Wpf.App

| File Path | Class Name | Purpose | Related Screen | Related Backend | TwinCAT Usage |
|---|---|---|---|---|---|
| `Nova.Wpf.App/App.xaml` | `App` | The layout of `App` | N/A | N/A | N/A |
| `Nova.Wpf.App/App.xaml.cs` | `App` | Code-behind of `App` | N/A | N/A | Subscribes and reads / writes |
| `Nova.Wpf.App/Calibrations/CameraNeedle/CameraNeedleCalibration.cs` | `CameraNeedleCalibration` | The Camera Needle tab of Config > Calibration: its buttons and its PLC talk. | Config > Calibration | `IDialogService` | Reads / writes |
| `Nova.Wpf.App/Calibrations/CameraNeedle/CameraNeedleView.xaml` | `CameraNeedleView` | The layout of `CameraNeedleView` | Config > Calibration | N/A | N/A |
| `Nova.Wpf.App/Calibrations/CameraNeedle/CameraNeedleView.xaml.cs` | `CameraNeedleView` | The Camera Needle tab's screen. | Config > Calibration | N/A | N/A |
| `Nova.Wpf.App/Calibrations/FiveAxis/FiveAxisCalibrationTab.cs` | `FiveAxisCalibrationTab` | The 5-Axis tab of Config > Calibration: its buttons, its files and the HMI's own sequence. | Config > Calibration | `IDialogService` | Subscribes and reads / writes |
| `Nova.Wpf.App/Calibrations/FiveAxis/FiveAxisView.xaml` | `FiveAxisView` | The layout of `FiveAxisView` | Config > Calibration | N/A | N/A |
| `Nova.Wpf.App/Calibrations/FiveAxis/FiveAxisView.xaml.cs` | `FiveAxisView` | The 5-Axis tab's screen. All its code is in FiveAxisCalibrationTab.cs. | Config > Calibration | N/A | N/A |
| `Nova.Wpf.App/Calibrations/NeedleModule/NeedleModuleCalibration.cs` | `NeedleModuleCalibration` | The Needle Module tab of Config > Calibration: its buttons and its PLC talk. | Config > Calibration | `IDialogService` | Reads / writes |
| `Nova.Wpf.App/Calibrations/NeedleModule/NeedleModuleView.xaml` | `NeedleModuleView` | The layout of `NeedleModuleView` | Config > Calibration | N/A | N/A |
| `Nova.Wpf.App/Calibrations/NeedleModule/NeedleModuleView.xaml.cs` | `NeedleModuleView` | The Needle Module tab's screen. | Config > Calibration | N/A | N/A |
| `Nova.Wpf.App/Calibrations/NinePoint/NinePointView.xaml` | `NinePointView` | The layout of `NinePointView` | Config > Calibration | N/A | N/A |
| `Nova.Wpf.App/Calibrations/NinePoint/NinePointView.xaml.cs` | `NinePointView` | The 9-Point tab. Everything is in this file: the buttons' Click methods, the PLC names and what is written on the screen. | Config > Calibration | N/A | PLC names only |
| `Nova.Wpf.App/Calibrations/StaticDynamic/StaticDynamicView.xaml` | `StaticDynamicView` | The layout of `StaticDynamicView` | Config > Calibration | N/A | N/A |
| `Nova.Wpf.App/Calibrations/StaticDynamic/StaticDynamicView.xaml.cs` | `StaticDynamicView` | The Static & Dynamic tab. Everything is in this file: the buttons' Click methods, the PLC names and what is written on the screen. | Config > Calibration | N/A | PLC names only |
| `Nova.Wpf.App/Config/IoConfigCsvLoader.cs` | `IoConfigCsvLoader` | Reads the digital I/O list from Data\Config.csv: a header row, then _,Type,CardNo,ExCardNo,Id,Name[,Ferrule[,Enabled]] - the layout V3's DIDO.LoadConfig parsed. | N/A | N/A | N/A |
| `Nova.Wpf.App/Config/SoftwareRelease.cs` | `SoftwareRelease` | The software's own version, hard coded as Audio SW DFM v5.4 slide 43 requires ("SW Version ID is hard coded in SW and shows on station card"). | N/A | N/A | N/A |
| `Nova.Wpf.App/Converters/AudioConverters.cs` | `AudioBoolToVisibilityConverter` | True to Visibility.Visible, false to Visibility.Collapsed; pass "invert" to reverse it. | N/A | implements `IValueConverter` | N/A |
| `Nova.Wpf.App/Converters/Boolean2DoubleConverter.cs` | `Boolean2DoubleConverter` | No summary comment in the code; the name is the only description | N/A | implements `IValueConverter` | N/A |
| `Nova.Wpf.App/Converters/Boolean2VisibilityReValueConverter.cs` | `Boolean2VisibilityReValueConverter` | No summary comment in the code; the name is the only description | N/A | implements `IValueConverter` | N/A |
| `Nova.Wpf.App/Converters/ColourNameToBrushConverter.cs` | `ColourNameToBrushConverter` | Converts a colour NAME held in data (e.g. the Vision Settings "Colour" column: "White", "Black", "Green") into a swatch brush. | N/A | implements `IValueConverter` | N/A |
| `Nova.Wpf.App/Converters/FilePathToImageConverter.cs` | `FilePathToImageConverter` | An image file path to a bitmap, read into memory at once so the vision software can keep writing and deleting its files. | N/A | implements `IValueConverter` | N/A |
| `Nova.Wpf.App/Converters/String2VisibilityConverter.cs` | `String2VisibilityConverter` | No summary comment in the code; the name is the only description | N/A | implements `IValueConverter` | N/A |
| `Nova.Wpf.App/DataTemplates.xaml` | `(resource dictionary)` | Shared styles, colours or templates | N/A | N/A | N/A |
| `Nova.Wpf.App/MainWindow.xaml` | `MainWindow` | The layout of `MainWindow` | N/A | N/A | N/A |
| `Nova.Wpf.App/MainWindow.xaml.cs` | `MainWindow` | Code-behind of `MainWindow` | N/A | N/A | N/A |
| `Nova.Wpf.App/Services/Access/AccessControlAdmin.cs` | `AccessControlAdmin` | IAccessControlAdmin over two files: the local access list (Data\AccessDatabase.json, the file JsonAccessControlService checks badges against) and the settings (Data\Settings\AccessControl.json). | Login, Setting > Access Control | implements `IAccessControlAdmin` | N/A |
| `Nova.Wpf.App/Services/Access/AppSession.cs` | `AppSession` | The signed-in session, opened from a granted access check (Audio SW DFM v5.4 slides 44 and 52). | Login, Setting > Access Control | implements `IAppSession` | N/A |
| `Nova.Wpf.App/Services/Access/IdleLogoutService.cs` | `IdleLogoutService` | Signs out an idle Level 2 or Level 3 operator - Audio SW DFM v5.4 slide 39: "For Level 2 and Level 3 users, if no operation is performed within 5 minutes, the system automatically logs out the user". | Login, Setting > Access Control | implements `IDisposable` | N/A |
| `Nova.Wpf.App/Services/Access/JsonAccessControlService.cs` | `JsonAccessControlService` | IAccessControlService backed by the local access list (Audio SW DFM v5.4 slide 52; Access Control V5.1 S1.2.3 "Access Control with Local DB"), read from Data\AccessDatabase.json. | Login, Setting > Access Control | implements `IAccessControlService` | N/A |
| `Nova.Wpf.App/Services/Access/MesAccessControlService.cs` | `MesAccessControlService` | IAccessControlService through MES - Access Control V5.1, API G_MACHINE_ACCESS_BY_USERNO. | Login, Setting > Access Control | implements `IAccessControlService` | N/A |
| `Nova.Wpf.App/Services/Access/RoutedAccessControlService.cs` | `RoutedAccessControlService` | The access check the GUI uses: the local list or MES, as the Access Control tab's "Access Control with MES" setting says (Access Control V5.1, 3.3.1.1). | Login, Setting > Access Control | implements `IAccessControlService` | N/A |
| `Nova.Wpf.App/Services/Comm/MesClient.cs` | `MesClient` | IMesClient over HTTP: posts the GetCmdResult body of the MES WebAPI and reads {"Result":...,"RetMsg":"..."} back. | N/A | implements `IMesClient`, `IDisposable` | N/A |
| `Nova.Wpf.App/Services/Devices/AxisService.cs` | `AxisService` | Registry over whatever axis set the composition root supplies — simulated axes on a dev PC, legacy Advantech adapters on the machine. | N/A | implements `IAxisService` | N/A |
| `Nova.Wpf.App/Services/Devices/CncHmiLauncher.cs` | `CncHmiLauncher` | Starts Beckhoff's CNC HMI as a program of its own. | N/A | implements `ICncHmiLauncher` | N/A |
| `Nova.Wpf.App/Services/Devices/CommDeviceService.cs` | `CommDeviceService` | Registry of TCP comm devices grouped by kind (CCD/Scanner/SFC), supplied by the composition root from the machine's *.json config. | N/A | implements `ICommDeviceService` | N/A |
| `Nova.Wpf.App/Services/Devices/ConnectionStatusService.cs` | `ConnectionStatusService` | Home screen Connection Status: the configured comm devices with their link state, plus the PLC. | N/A | implements `IConnectionStatusService`, `IDisposable` | N/A |
| `Nova.Wpf.App/Services/Devices/CylinderService.cs` | `CylinderService` | Registry over whatever cylinder set the composition root supplies — simulated on a dev PC, legacy CylinderHelperLib adapters on the machine. | N/A | implements `ICylinderService` | N/A |
| `Nova.Wpf.App/Services/Devices/DigitalInputLoadCellMonitorService.cs` | `DigitalInputLoadCellMonitorService` | Loadcell monitor backed by digital inputs. | N/A | implements `ILoadCellMonitorService`, `IDisposable` | N/A |
| `Nova.Wpf.App/Services/Devices/FolderCcdImageSource.cs` | `FolderCcdImageSource` | ICcdImageSource over the folder the vision software saves its images to (App.config VisionImageFolder): the newest image files in it, or in any folder below it, newest first. | N/A | implements `ICcdImageSource`, `IDisposable` | N/A |
| `Nova.Wpf.App/Services/Devices/StepperService.cs` | `StepperService` | Registry over whatever stepper set the composition root supplies — simulated on a dev PC, TwinCAT adapters over Master.Configuration's StepperObjects on the machine. | N/A | implements `IStepperService` | N/A |
| `Nova.Wpf.App/Services/Devices/VacuumService.cs` | `VacuumService` | Registry over whatever vacuum set the composition root supplies — simulated on a dev PC, legacy VacuumHelperLib adapters on the machine. | N/A | implements `IVacuumService` | N/A |
| `Nova.Wpf.App/Services/Hive/EarlyWarningService.cs` | `EarlyWarningService` | IEarlyWarning - S17 Early Warning For Identifying Common Defect Factors X3. | N/A | implements `IEarlyWarning` | N/A |
| `Nova.Wpf.App/Services/Hive/GluePotLifePoller.cs` | `GluePotLifePoller` | S2.4.4.4 section 2.2 (Pot Life Expiry Warning): once the HMI has started, MES is asked every minute, glue by glue, how long each open cartridge has left - GET_GLUE_TIME_LEFT with the gantry's glue SN as serial_Number (page 4). | N/A | implements `IDisposable` | N/A |
| `Nova.Wpf.App/Services/Hive/GlueWarningMonitor.cs` | `GlueWarningMonitor` | Watches the glue and nozzles while the machine runs and raises the warnings of S2.4.4.4 Health & Early-warning. | N/A | implements `IDisposable` | N/A |
| `Nova.Wpf.App/Services/Hive/HashKeyGuard.cs` | `HashKeyGuard` | Asks MES whether the machine's files are still the approved ones every time HIVE switches to Running (S3.6, flow steps 10 to 13). | N/A | implements `IDisposable` | N/A |
| `Nova.Wpf.App/Services/Hive/HashKeyService.cs` | `HashKeyService` | IHashKeyService: the file behind each hash key is kept in Data\Settings\HashKeys.json, and each key's SHA-1 is read live. | N/A | implements `IHashKeyService` | N/A |
| `Nova.Wpf.App/Services/Hive/JsonMaintenanceChecklistStore.cs` | `JsonMaintenanceChecklistStore` | Atomic JSON persistence for the Maintenance Checker schedule and submission retry queue in Data\Settings\MaintenanceChecklistState.json. | N/A | implements `IMaintenanceChecklistStore` | N/A |
| `Nova.Wpf.App/Services/Hive/MaintenanceChecklistService.cs` | `MaintenanceChecklistService` | Local Maintenance Checker scheduling (hourly reminders starting at 09:00 local time; Daily 24h, Weekly 168h, Monthly 720h intervals), validation, persistence, and retry. | N/A | implements `IMaintenanceChecklistService` | N/A |
| `Nova.Wpf.App/Services/Hive/MaintenanceReminder.cs` | `MaintenanceReminder` | The Maintenance Checker's pop-up (Audio SW DFM v5.6 p.34): from 9:00 on, once an hour, on whatever page is open, until MES has accepted the daily / weekly / monthly check. | N/A | implements `IDisposable` | N/A |
| `Nova.Wpf.App/Services/Hive/MesMaintenanceChecklistTransport.cs` | `MesMaintenanceChecklistTransport` | The Maintenance Checker's Download and Upload buttons (DFM v5.6 pp.32-35, PD-01) over the MES GetCmdResult API. | N/A | implements `IMaintenanceChecklistTransport` | N/A |
| `Nova.Wpf.App/Services/Hive/MesStateReporter.cs` | `MesStateReporter` | Reports every HIVE state change to MES as well (S1.1.2 Machine State Reporting to MES V5.0, /api/machine/collmachinestatefromcard). | N/A | implements `IDisposable` | N/A |
| `Nova.Wpf.App/Services/Hive/NozzleHealthGuard.cs` | `NozzleHealthGuard` | The health check before the first unit after a nozzle change (S3.3 PD-12, "MES check Nozzle / tunnel Health status data (Input of the first product)"). | N/A | implements `IDisposable` | N/A |
| `Nova.Wpf.App/Services/Hive/PictureQuantityCheck.cs` | `PictureQuantityCheck` | IPictureQuantityCheck - Audio Picture Upload Quantity Check (T5, X7). | N/A | implements `IPictureQuantityCheck` | N/A |
| `Nova.Wpf.App/Services/Hive/UnitImagePackager.cs` | `UnitImagePackager` | A finished unit's AOI images for Insight (Audio Picture Upload Quantity Check T5 X7; DFM slides 19 and 20): found, counted against the picture quantity limits, and sent with the unit's machine_data as one zip. | N/A | N/A | N/A |
| `Nova.Wpf.App/Services/Hive/ValveSerialMonitor.cs` | `ValveSerialMonitor` | S3.1 PD-04 Valve Change V4.1, point 4: for a valve with an internal serial number the software reads the SN from the valve's controller every 5 minutes, on the clock, and compares it with the SN recorded in the configuration file. | N/A | implements `IDisposable` | N/A |
| `Nova.Wpf.App/Services/Localization/AlarmTextLocalizer.cs` | `AlarmTextLocalizer` | Alarm messages and details in the language chosen on the Setting page. | Setting > Localization | N/A | N/A |
| `Nova.Wpf.App/Services/Localization/CalendarLanguageFix.cs` | `CalendarLanguageFix` | Forces every calendar popup in the app to render in English. | Setting > Localization | N/A | N/A |
| `Nova.Wpf.App/Services/Localization/DescriptionFile.cs` | `DescriptionFile` | A CSV file with one row per item and one Description_<language> column per language (Description_English, Description_zh-CN, Description_vi), as Odyssey.Master_V3's Data\Config.csv. | Setting > Localization | N/A | N/A |
| `Nova.Wpf.App/Services/Localization/HandyControlEnglishStrings.cs` | `HandyControlEnglishStrings` | Makes HandyControl's own UI strings render in English. | Setting > Localization | N/A | N/A |
| `Nova.Wpf.App/Services/Localization/UiTextTranslator.cs` | `UiTextTranslator` | English text in, selected language out - for text the view models build themselves (status lines, dialog messages, tab titles, grid captions). | Setting > Localization | N/A | N/A |
| `Nova.Wpf.App/Services/Localization/WpfDescriptionService.cs` | `WpfDescriptionService` | The Config Description tab's two sources, and the names the screens show from them: * I/O Points - Data\Config.csv, the same file the I/O list is loaded from. | Setting > Localization | implements `IDescriptionService` | N/A |
| `Nova.Wpf.App/Services/Localization/WpfLocalizationEditorService.cs` | `WpfLocalizationEditorService` | Reads and writes the Strings*.resx files for the Localization Editor tab. | Setting > Localization | implements `ILocalizationEditorService` | N/A |
| `Nova.Wpf.App/Services/Localization/WpfLocalizationService.cs` | `WpfLocalizationService` | English / Chinese / Vietnamese for the WPF HMI, over Teal.Library.Localization. | Setting > Localization | implements `ILocalizationService` | N/A |
| `Nova.Wpf.App/Services/Logging/CurrentShift.cs` | `CurrentShift` | The name of the shift running now, from the shift master in TEAL_Master, for records the HMI stamps itself (glue weighings). | N/A | N/A | N/A |
| `Nova.Wpf.App/Services/Logging/FileAccessLog.cs` | `FileAccessLog` | Writes access events to Access_yyyyMMdd.log in the machine log folder - Audio SW DFM v5.4 slide 44, "All L1/L2/L3 actions are recorded in machine log". | N/A | implements `IAccessLog` | N/A |
| `Nova.Wpf.App/Services/Logging/MachineHealthRecorder.cs` | `MachineHealthRecorder` | Feeds [HealthData] - the run, down and idle time the shift status and OEE are worked out from - from the PLC's E_MachineState, pushed through the shared subscriptions. | N/A | implements `IDisposable` | Subscribes |
| `Nova.Wpf.App/Services/Logging/MachineRecordStore.cs` | `MachineRecordStore` | The machine's event records that are not in TEAL_Master - glue weighings and measured coordinates - as one CSV file per kind and day: {folder}\{kind}\{kind}_yyyyMMdd.csv. | N/A | N/A | N/A |
| `Nova.Wpf.App/Services/Logging/RunningLogService.cs` | `RunningLogService` | Drains Teal.Library.Log.Logger.logQueue into the UI, mirroring V3's HomeScreen.ProcessLogInBackgroud(): a 1s poll, at most 50 lines per pass, with a re-entrancy guard so a slow UI tick can't stack up overlapping drains. | N/A | implements `IRunningLogService`, `IDisposable` | N/A |
| `Nova.Wpf.App/Services/Logging/WindowsLogFolderService.cs` | `WindowsLogFolderService` | Windows implementation of ILogFolderService: path from App.config "LogFilePath" (same key as V3), opened via Windows Explorer. | N/A | implements `ILogFolderService` | N/A |
| `Nova.Wpf.App/Services/Rms/HttpRmsTransport.cs` | `HttpRmsTransport` | The CM's RMS over HTTP, as the RMS Implementation SOP (2026-06-23) logs it: POST http://{host}/api/Machine/GetRmsActive {"terminalName":"ITBG_E02-1FT-01B_1_STATION120"} {"Result":true,"Message":"Success","Data":{"Side":"L","Ver... | Setting > RMS | implements `IRmsTransport`, `IDisposable` | N/A |
| `Nova.Wpf.App/Services/Rms/JsonRmsSettingsStore.cs` | `JsonRmsSettingsStore` | The RMS tab's settings, in Data\Settings\RmsSettings.json. | Setting > RMS | implements `IRmsSettingsStore` | N/A |
| `Nova.Wpf.App/Services/Rms/JsonRmsStateStore.cs` | `JsonRmsStateStore` | Persists local RMS version/hash metadata in Data\Settings\RmsState.json using atomic replace semantics. | Setting > RMS | implements `IRmsStateStore` | N/A |
| `Nova.Wpf.App/Services/Rms/RmsLog.cs` | `RmsLog` | The RMS install log: one file per day, and its latest lines for the RMS tab. | Setting > RMS | implements `IRmsLog` | N/A |
| `Nova.Wpf.App/Services/Rms/RmsPackageApplier.cs` | `RmsPackageApplier` | Safely validates, stages, backs up, applies, and rolls back RMS parameter archives without overwriting machine-local configuration or runtime state. | Setting > RMS | N/A | PLC names only |
| `Nova.Wpf.App/Services/Rms/RmsSyncService.cs` | `RmsSyncService` | Recipe Management System (Audio SW DFM v5.6 pp.46-49, RMS Implementation SOP 2026-06-23): on START the machine's global files are put back to the golden recipe. | Setting > RMS | implements `IRmsSyncService` | N/A |
| `Nova.Wpf.App/Services/Stores/ConfigFileMachineIdentityService.cs` | `ConfigFileMachineIdentityService` | Reads the machine identity from Data\config.txt (an XML document despite the extension) — the same file the WinForms app's UIHelper.LoadMachineDetails() read. | N/A | implements `IMachineIdentityService` | N/A |
| `Nova.Wpf.App/Services/Stores/CsvExportService.cs` | `CsvExportService` | ICsvExportService using the WPF save dialog and V3's exact CSV shape (Report_Screen.writeCSV): header line of column names, then one line per row, comma separated, with any value containing a comma wrapped in quotes and DBNull ... | N/A | implements `ICsvExportService` | N/A |
| `Nova.Wpf.App/Services/Stores/GantryRecipeFile.cs` | `GantryRecipeFile` | The recipe file of one gantry: {data folder}\{gantry Name}.xlsx, or {gantry Name}.csv when there is no .xlsx. | N/A | N/A | N/A |
| `Nova.Wpf.App/Services/Stores/JsonConsumableStore.cs` | `JsonConsumableStore` | IConsumableStore in Data\Settings\Consumables.json - the "configuration file" S3.1 records the valve SN in. | N/A | implements `IConsumableStore` | N/A |
| `Nova.Wpf.App/Services/Stores/JsonMachineSettingsService.cs` | `JsonMachineSettingsService` | No summary comment in the code; the name is the only description | N/A | implements `IMachineSettingsService` | N/A |
| `Nova.Wpf.App/Services/Stores/JsonMaintenanceStore.cs` | `JsonMaintenanceStore` | IMaintenanceStore in Data\Settings\Maintenance.json. | N/A | implements `IMaintenanceStore` | N/A |
| `Nova.Wpf.App/Services/Stores/JsonPdataMappingService.cs` | `JsonPdataMappingService` | IPdataMappingService over the PDATA folder beside the exe. | N/A | implements `IPdataMappingService` | N/A |
| `Nova.Wpf.App/Services/Stores/JsonRecipeService.cs` | `JsonRecipeService` | Legacy format, read once when there is no CSV: { "Channels": [ { Name, PlcChannel, Axes: [ { Axis, Servo } ], Positions } ] }. | N/A | implements `IRecipeService` | N/A |
| `Nova.Wpf.App/Services/Stores/JsonStationProfileService.cs` | `JsonStationProfileService` | Station profile stored as Data\Settings\StationProfile.json, alongside the recipe and machine-settings JSON the other screens already write. | N/A | implements `IStationProfileService` | N/A |
| `Nova.Wpf.App/Services/Stores/MachineContext.cs` | `MachineContext` | Mode, bypass and maintenance-station state held by the HMI for the Device Settings tab. | N/A | implements `IMachineContext` | N/A |
| `Nova.Wpf.App/Services/Twincat/Calibration/TwincatFiveAxisMotion.cs` | `TwincatFiveAxisMotion` | IFiveAxisMotion through each axis's own block, FB_CncSD (ICncChannelService.MoveAxisToAsync, the same move as the CNC tab's): a pose is axes enabled, channel in Auto mode, then X, Y, Z, B and C each moved to its position with t... | N/A | implements `IFiveAxisMotion` | PLC names only |
| `Nova.Wpf.App/Services/Twincat/Connection/ILibraryStatusSource.cs` | `ILibraryStatusSource` | A TwinCAT device adapter that has the library read its current status when a screen starts showing it, before the PLC pushes any change - so a monitor publishes the device then as well as on each push. | N/A | N/A | N/A |
| `Nova.Wpf.App/Services/Twincat/Connection/ITwincatStatusSource.cs` | `ITwincatStatusSource` | A TwinCAT device adapter whose status is built from symbols it registered with PlcSubscriptions, so a monitor can tell which devices a value the PLC pushed belongs to. | N/A | N/A | Subscribes |
| `Nova.Wpf.App/Services/Twincat/Connection/PlcValues.cs` | `PlcValues` | One-off reads of mapped PLC values, for data the PLC holds for one event (a finished unit, a weighing). | N/A | N/A | Reads / writes |
| `Nova.Wpf.App/Services/Twincat/Connection/TwincatPlcConnection.cs` | `TwincatPlcConnection` | The one ADS connection to the PLC runtime, shared by every TwinCAT device adapter. | N/A | implements `IPlcConnection`, `IDisposable` | ADS directly |
| `Nova.Wpf.App/Services/Twincat/Data/TwincatDispenserDataService.cs` | `TwincatDispenserDataService` | No summary comment in the code; the name is the only description | N/A | implements `IDispenserDataService` | Subscribes and reads / writes |
| `Nova.Wpf.App/Services/Twincat/Data/TwincatParameterValueSource.cs` | `TwincatParameterValueSource` | IParameterValueSource from the PLC: the Parameter Dashboard's live values (DFM slide 43), each spec-limit parameter read from the PLC variable the symbol map (Data\PlcSymbols.json, section Parameters) gives it. | N/A | implements `IParameterValueSource` | Subscribes |
| `Nova.Wpf.App/Services/Twincat/Data/TwincatPlcDeviceService.cs` | `TwincatPlcDeviceService` | IPlcDeviceService over one kind of PLC device block (symbol map: ThirdPartyDevices.Dispenser / Weighing / Vibration). | N/A | implements `IPlcDeviceService` | Subscribes and reads / writes |
| `Nova.Wpf.App/Services/Twincat/Data/VibrationWarningMonitor.cs` | `VibrationWarningMonitor` | Shows a pop-up when a vibration sensor's warning or over-limit bit goes TRUE (symbol map ThirdPartyDevices.Vibration: VibrationWarning, OverJerk, TemperatureWarning, OverTemperature), whatever page is on screen. | N/A | implements `IDisposable` | Subscribes |
| `Nova.Wpf.App/Services/Twincat/Devices/TwincatAxisAdapter.cs` | `TwincatAxisAdapter` | Nova IAxis over one Beckhoff library servo. | N/A | implements `IAxis`, `ILiveStatus`, `ITwincatStatusSource`, `ILibraryStatusSource` | Subscribes and reads / writes |
| `Nova.Wpf.App/Services/Twincat/Devices/TwincatAxisMonitorService.cs` | `TwincatAxisMonitorService` | Live axis and stepper status. | N/A | implements `IAxisMonitorService`, `IDisposable` | Subscribes |
| `Nova.Wpf.App/Services/Twincat/Devices/TwincatCncAxisAdapter.cs` | `TwincatCncAxisAdapter` | One axis of a CNC channel, behind IAxis so the Setting page's CNC tab can jog it and teach from its position. | N/A | implements `IAxis`, `ITwincatStatusSource`, `ILiveStatus` | Subscribes and reads / writes |
| `Nova.Wpf.App/Services/Twincat/Devices/TwincatCncChannelService.cs` | `TwincatCncChannelService` | ICncChannelService over the PLC's CNC channel interface (GVL_Channel_Interface.CNCData.CNC_Ch[n], ST_ChannelData): every member of ST_UI_To_PLC is written one by one (never the whole struct - the PLC's dispensing sequence write... | N/A | implements `ICncChannelService` | Subscribes and reads / writes |
| `Nova.Wpf.App/Services/Twincat/Devices/TwincatCylinderAdapter.cs` | `TwincatCylinderAdapter` | Nova ICylinder over one Beckhoff library cylinder bound to its valve outputs and reed inputs in the PLC. | N/A | implements `ICylinder`, `ILiveStatus`, `ITwincatStatusSource`, `ILibraryStatusSource` | Subscribes and reads / writes |
| `Nova.Wpf.App/Services/Twincat/Devices/TwincatDevices.cs` | `TwincatDevices` | Puts the Beckhoff library devices Master.Configuration created (DeviceObjects, keyed by its enums) behind the Nova contracts. | N/A | N/A | Subscribes and reads / writes |
| `Nova.Wpf.App/Services/Twincat/Devices/TwincatStepperAdapter.cs` | `TwincatStepperAdapter` | Nova IStepper over one Beckhoff library I/O stepper, driven from the Stepper tab. | N/A | implements `IStepper`, `ILiveStatus`, `ITwincatStatusSource`, `ILibraryStatusSource` | Subscribes and reads / writes |
| `Nova.Wpf.App/Services/Twincat/Devices/TwincatTcpDeviceAdapter.cs` | `TwincatTcpDeviceAdapter` | Nova INetworkProtocol over one Beckhoff library TCP/IP device (scanner, vision or robot) - what the Connect, Disconnect and Trigger buttons of the TCP/IP page call. | N/A | implements `INetworkProtocol`, `ITwincatStatusSource` | Subscribes and reads / writes |
| `Nova.Wpf.App/Services/Twincat/Devices/TwincatVacuumAdapter.cs` | `TwincatVacuumAdapter` | Nova IVacuum over one Beckhoff library vacuum. | N/A | implements `IVacuum`, `ILiveStatus`, `ITwincatStatusSource`, `ILibraryStatusSource` | Subscribes and reads / writes |
| `Nova.Wpf.App/Services/Twincat/HmiDisplay/CNC_SD_HMI_DISPLAY.cs` | `CNC_SD_HMI_DISPLAY` | The PLC's CNC_SD_HMI_DISPLAY (MAIN.cnccall.cnc[n].HMI_DISPLAY, FB_CncSD), field for field: the status of one CNC axis. | N/A | N/A | Mirror of a PLC struct |
| `Nova.Wpf.App/Services/Twincat/HmiDisplay/CYLINDER_SD_HMI_DISPLAY.cs` | `CYLINDER_SD_HMI_DISPLAY` | A cylinder's HMI display: what the cylinder board shows, in FB_CylinderSD's terms (work = extended, home = retracted). | N/A | implements `ICylinderHmiDisplay` | Mirror of a PLC struct |
| `Nova.Wpf.App/Services/Twincat/HmiDisplay/HmiDisplayStatus.cs` | `HmiDisplayStatus` | One device's live status. When a screen starts showing the device (Follow), the library reads its current status once - the device's Update...Properties, into the library object's properties - so the screen has it straight away... | N/A | N/A | Mirror of a PLC struct |
| `Nova.Wpf.App/Services/Twincat/HmiDisplay/HmiDisplays.cs` | `HmiDisplays` | Where each device's live status comes from. | N/A | N/A | Mirror of a PLC struct |
| `Nova.Wpf.App/Services/Twincat/HmiDisplay/IAxisHmiDisplay.cs` | `IAxisHmiDisplay` | A servo's or stepper's HMI display struct - what the PLC publishes for the Axis and Stepper tabs. | N/A | N/A | Mirror of a PLC struct |
| `Nova.Wpf.App/Services/Twincat/HmiDisplay/ICylinderHmiDisplay.cs` | `ICylinderHmiDisplay` | A cylinder's HMI display struct - what the PLC publishes for the cylinder board. | N/A | N/A | Mirror of a PLC struct |
| `Nova.Wpf.App/Services/Twincat/HmiDisplay/INetworkHmiDisplay.cs` | `INetworkHmiDisplay` | A TCP/IP device's HMI display struct - what the PLC publishes about a CCD or scanner. | N/A | N/A | Mirror of a PLC struct |
| `Nova.Wpf.App/Services/Twincat/HmiDisplay/IVacuumHmiDisplay.cs` | `IVacuumHmiDisplay` | A vacuum's HMI display struct - what the PLC publishes for the vacuum board. | N/A | N/A | Mirror of a PLC struct |
| `Nova.Wpf.App/Services/Twincat/HmiDisplay/SERVO_SD_HMI_DISPLAY.cs` | `SERVO_SD_HMI_DISPLAY` | The PLC's SERVO_SD_HMI_DISPLAY (FB_ServoSD.HMI_DISPLAY), field for field. | N/A | implements `IAxisHmiDisplay` | Mirror of a PLC struct |
| `Nova.Wpf.App/Services/Twincat/HmiDisplay/ST_PLC_To_UI.cs` | `ST_PLC_To_UI` | The PLC's ST_PLC_To_UI (GVL_Channel_Interface.CNCData.CNC_Ch[n].PlcToUi), field for field: what one CNC channel reports to the HMI. | N/A | N/A | Mirror of a PLC struct |
| `Nova.Wpf.App/Services/Twincat/HmiDisplay/ST_STEPPER_STATUS.cs` | `ST_STEPPER_STATUS` | An I/O stepper's status in FB_StepperSD (stepperdata[Id].status), the struct the library gives as its HMI display on the Stepper tab. | N/A | implements `IAxisHmiDisplay` | Mirror of a PLC struct |
| `Nova.Wpf.App/Services/Twincat/HmiDisplay/VACUUM_SD_HMI_DISPLAY.cs` | `VACUUM_SD_HMI_DISPLAY` | A vacuum's HMI display: what the vacuum board shows. | N/A | implements `IVacuumHmiDisplay` | Mirror of a PLC struct |
| `Nova.Wpf.App/Services/Twincat/HmiDisplay/typeCylFBIn.cs` | `typeCylFBIn` | A cylinder's inputs in FB_CylinderSD (typeCylFB.in), the struct the library gives as the cylinder's HMI display while the PLC has no CYLINDER_SD_HMI_DISPLAY: its sensors are what the cylinder board shows. | N/A | implements `ICylinderHmiDisplay` | Mirror of a PLC struct |
| `Nova.Wpf.App/Services/Twincat/HmiDisplay/typeScnFBstatus.cs` | `typeScnFBstatus` | A scanner's status (typeScnFB.status), the struct the library gives as the scanner's HMI display: what the Home page's connection list and the Scanner tab show. | N/A | implements `INetworkHmiDisplay` | Mirror of a PLC struct |
| `Nova.Wpf.App/Services/Twincat/HmiDisplay/typeVacFB.cs` | `typeVacFB` | A vacuum's whole data block in FB_VacuumMapping (vacuumdata[Id], typeVacFB), the struct the library gives as the vacuum's HMI display while the PLC has no VACUUM_SD_HMI_DISPLAY: the board needs the sensor (in) and what FB_Vacuu... | N/A | implements `IVacuumHmiDisplay` | Mirror of a PLC struct |
| `Nova.Wpf.App/Services/Twincat/HmiDisplay/typeVisionFBstatus.cs` | `typeVisionFBstatus` | A CCD's status (typeVisionFB.status), the struct the library gives as the CCD's HMI display: what the Home page's connection list and the Camera tab show. | N/A | implements `INetworkHmiDisplay` | Mirror of a PLC struct |
| `Nova.Wpf.App/Services/Twincat/IO/TwincatDeviceIOService.cs` | `TwincatDeviceIOService` | The IO service. The IO points are Data\Config.csv's. | I/O Diagnostics, Door Lock, Home sensors | implements `IDigitalIOService`, `ILiveStatus` | Subscribes and reads / writes |
| `Nova.Wpf.App/Services/Twincat/IO/TwincatRobotIOService.cs` | `TwincatRobotIOService` | The robots' EtherCAT I/O. Each robot's inputs and outputs are read through the Beckhoff library's TwincatRobot - ReadAllInput and ReadAllOutput, the PLC's Robot{Id}_hw_IO_GVL.hwInputs and hwOutputs, the spares left out - and a ... | I/O Diagnostics, Door Lock, Home sensors | implements `IRobotIOService`, `ILiveStatus` | Reads / writes |
| `Nova.Wpf.App/Services/Twincat/IO/TwincatSensorService.cs` | `TwincatSensorService` | ISensorService from the machine: the Sensor Connection Dashboard of DFM slide 55, over the sensor list in Data\Settings\Sensors.json. | I/O Diagnostics, Door Lock, Home sensors | implements `ISensorService`, `ILiveStatus` | Subscribes and reads / writes |
| `Nova.Wpf.App/Services/Twincat/Logging/CustomLogs/CustomLogDatabase.cs` | `CustomLogDatabase` | Saves each custom log row in the database; the model decides where: ProductionLogModel: [ProductionData], which Home and the Data page read; every other model: its log's own table [CustomLog_{key}], each field in the column of ... | N/A | N/A | N/A |
| `Nova.Wpf.App/Services/Twincat/Logging/CustomLogs/CustomLogs.cs` | `CustomLogs` | Every custom log of the HMI, one per kind of data. | N/A | N/A | Mirror of a PLC struct |
| `Nova.Wpf.App/Services/Twincat/Logging/CustomLogs/DryRunLogModel.cs` | `DryRunLogModel` | No summary comment in the code; the name is the only description | N/A | N/A | Mirror of a PLC struct |
| `Nova.Wpf.App/Services/Twincat/Logging/CustomLogs/FUN_AUX_CNC_model.cs` | `FUN_AUX_CNC_model` | No summary comment in the code; the name is the only description | N/A | N/A | Mirror of a PLC struct |
| `Nova.Wpf.App/Services/Twincat/Logging/CustomLogs/ProductionLogModel.cs` | `ProductionLogModel` | SAMPLE custom log model: one row of the production log. | N/A | N/A | Mirror of a PLC struct |
| `Nova.Wpf.App/Services/Twincat/Logging/CustomLogs/Servo_Loops/Servo_LoopModelB1.cs` | `Servo_LoopModelB1` | No summary comment in the code; the name is the only description | N/A | N/A | Mirror of a PLC struct |
| `Nova.Wpf.App/Services/Twincat/Logging/CustomLogs/Servo_Loops/Servo_LoopModelB2.cs` | `Servo_LoopModelB2` | No summary comment in the code; the name is the only description | N/A | N/A | Mirror of a PLC struct |
| `Nova.Wpf.App/Services/Twincat/Logging/CustomLogs/Servo_Loops/Servo_LoopModelC1.cs` | `Servo_LoopModelC1` | No summary comment in the code; the name is the only description | N/A | N/A | Mirror of a PLC struct |
| `Nova.Wpf.App/Services/Twincat/Logging/CustomLogs/Servo_Loops/Servo_LoopModelC2.cs` | `Servo_LoopModelC2` | No summary comment in the code; the name is the only description | N/A | N/A | Mirror of a PLC struct |
| `Nova.Wpf.App/Services/Twincat/Logging/CustomLogs/Servo_Loops/Servo_LoopModelX1.cs` | `Servo_LoopModelX1` | No summary comment in the code; the name is the only description | N/A | N/A | Mirror of a PLC struct |
| `Nova.Wpf.App/Services/Twincat/Logging/CustomLogs/Servo_Loops/Servo_LoopModelX2.cs` | `Servo_LoopModelX2` | No summary comment in the code; the name is the only description | N/A | N/A | Mirror of a PLC struct |
| `Nova.Wpf.App/Services/Twincat/Logging/CustomLogs/Servo_Loops/Servo_LoopModelY1.cs` | `Servo_LoopModelY1` | No summary comment in the code; the name is the only description | N/A | N/A | Mirror of a PLC struct |
| `Nova.Wpf.App/Services/Twincat/Logging/CustomLogs/Servo_Loops/Servo_LoopModelY2.cs` | `Servo_LoopModelY2` | No summary comment in the code; the name is the only description | N/A | N/A | Mirror of a PLC struct |
| `Nova.Wpf.App/Services/Twincat/Logging/CustomLogs/Servo_Loops/Servo_LoopModelZ1.cs` | `Servo_LoopModelZ1` | No summary comment in the code; the name is the only description | N/A | N/A | Mirror of a PLC struct |
| `Nova.Wpf.App/Services/Twincat/Logging/CustomLogs/Servo_Loops/Servo_LoopModelZ2.cs` | `Servo_LoopModelZ2` | No summary comment in the code; the name is the only description | N/A | N/A | Mirror of a PLC struct |
| `Nova.Wpf.App/Services/Twincat/Logging/CustomLogs/StaticDynamicLogModel.cs` | `StaticDynamicLogModel` | One row of the Static / Dynamic log: one vision command of a run. | N/A | N/A | Mirror of a PLC struct |
| `Nova.Wpf.App/Services/Twincat/Logging/PlcCustomLogBridge.cs` | `PlcCustomLogBridge` | Takes the rows the PLC's custom logs (FB_CustomLog) queue and writes each one through its ICustomLog. | N/A | implements `IDisposable` | Subscribes and reads / writes |
| `Nova.Wpf.App/Services/Twincat/Logging/PlcSequenceLog.cs` | `PlcSequenceLog` | The PLC sequences' logs, in the running log. | N/A | implements `IDisposable` | Subscribes |
| `Nova.Wpf.App/Services/Twincat/Logging/ST_SeqLog.cs` | `ST_SeqLog` | What one PLC module's sequence last reported. | N/A | N/A | N/A |
| `Nova.Wpf.App/Services/Twincat/Machine/TwincatHmiHeartbeat.cs` | `TwincatHmiHeartbeat` | Tells the PLC the HMI is running: a counter (UDINT, symbol map: Commands.Heartbeat) written every 500 ms. | N/A | N/A | Subscribes and reads / writes |
| `Nova.Wpf.App/Services/Twincat/Machine/TwincatHomingService.cs` | `TwincatHomingService` | IHomingService over two PLC BOOLs: the command the button sets TRUE, and the done bit the PLC raises when homing has finished. | N/A | implements `IHomingService` | Subscribes and reads / writes |
| `Nova.Wpf.App/Services/Twincat/Machine/TwincatMachineModeLink.cs` | `TwincatMachineModeLink` | IMachineModeLink on the PLC: the run mode (FB_RunModeMapping), the bypass selections and the maintenance stations, all named in the symbol map (sections RunMode and Bypass). | N/A | implements `IMachineModeLink` | Subscribes and reads / writes |
| `Nova.Wpf.App/Services/Twincat/Machine/TwincatMachineOrchestrator.cs` | `TwincatMachineOrchestrator` | The indicator bar's Start / Pause / Stop buttons and the Setting page's Manual tab's manual mode, on the PLC's mode selection (FB_ModeSelection, behind MAIN.modecall). | N/A | implements `IMachineOrchestrator` | Subscribes and reads / writes |
| `Nova.Wpf.App/Services/Twincat/Mapping/DeviceBlockSymbols.cs` | `DeviceBlockSymbols` | One kind of third-party device: its instances and the members of its data block, by the logical key its Manual tab uses. | N/A | N/A | PLC names only |
| `Nova.Wpf.App/Services/Twincat/Mapping/PlcSymbolCheck.cs` | `PlcSymbolCheck` | Looks every variable of PlcSymbolMap up in the PLC and reports the ones that are not there, so a renamed or not yet implemented PLC variable is seen at startup rather than when its button is pressed. | N/A | N/A | Subscribes and reads / writes |
| `Nova.Wpf.App/Services/Twincat/Mapping/PlcSymbolMap.cs` | `PlcSymbolMap` | Every TwinCAT variable name the HMI uses, in one place: Data\PlcSymbols.json. | N/A | N/A | PLC names only |
| `Nova.Wpf.App/Services/Twincat/Mapping/RecordSymbols.cs` | `GlueWeighingSymbols` | One glue weighing, read each time Count steps up. | N/A | N/A | PLC names only |
| `Nova.Wpf.App/Services/Twincat/Recipes/TwincatRecipeService.cs` | `TwincatRecipeService` | IPlcRecipeService over the PLC's recipe block, FB_RecipeMapping (symbol map: Recipe.Gantry, e.g. | Config > Recipe | implements `IPlcRecipeService` | Subscribes and reads / writes |
| `Nova.Wpf.App/Services/Twincat/Unit/AuditResultWatcher.cs` | `AuditResultWatcher` | The results of the two audit procedures that are not finished units, taken from the PLC and uploaded to HIVE while their planned downtime is on: PD-13 CCD Repeatability Testing (S3.4 V3.0): each capture the PLC counts (symbol m... | N/A | N/A | Subscribes and reads / writes |
| `Nova.Wpf.App/Services/Twincat/Unit/DryRunLogToHive.cs` | `DryRunLogToHive` | In the 24-hour dry run, each row of the PLC's DryRun custom log is one finished unit: it is reported to HIVE, which also writes it into the remote qualification log. | N/A | N/A | N/A |
| `Nova.Wpf.App/Services/Twincat/Unit/HiveUnitDataBuilder.cs` | `HiveUnitDataBuilder` | Collects what HIVE is told about one finished unit - its machine_data payload (Audio SW DFM v5.4 S1.2, slides 15 to 19). | N/A | N/A | Reads / writes |
| `Nova.Wpf.App/Services/Twincat/Unit/PlcEventCounter.cs` | `PlcEventCounter` | An event the PLC reports by counting one variable up (a finished unit, a finished weighing). | N/A | N/A | Subscribes |
| `Nova.Wpf.App/Services/Twincat/Unit/PlcUnitDoneWatcher.cs` | `PlcUnitDoneWatcher` | What happens when the PLC finishes a unit. | N/A | N/A | Subscribes and reads / writes |
| `Nova.Wpf.App/Services/Twincat/Unit/ProductionLogRecorder.cs` | `ProductionLogRecorder` | Saves each row of the PLC's production custom log (ProductionLogModel) as one [ProductionData] row - the rows Home and the Data page read. | N/A | N/A | N/A |
| `Nova.Wpf.App/Services/Twincat/Unit/UnitUploadNgSignal.cs` | `UnitUploadNgSignal` | S12 Data Upload Process Flow: a unit HIVE failed, or did not confirm after its tries, must not go to the next station. | N/A | N/A | Reads / writes |
| `Nova.Wpf.App/Services/Ui/WpfDialogService.cs` | `WpfDialogService` | WPF dialogs, callable from any thread. | N/A | implements `IDialogService` | N/A |
| `Nova.Wpf.App/Services/Ui/WpfFileDialogService.cs` | `WpfFileDialogService` | IFileDialogService over the Win32 file dialogs. | N/A | implements `IFileDialogService` | N/A |
| `Nova.Wpf.App/Services/Ui/WpfNavigationService.cs` | `WpfNavigationService` | No summary comment in the code; the name is the only description | N/A | implements `INavigationService` | N/A |
| `Nova.Wpf.App/Views/Auth/LoginView.xaml` | `LoginView` | The layout of `LoginView` | Login | N/A | N/A |
| `Nova.Wpf.App/Views/Auth/LoginView.xaml.cs` | `LoginView` | Captures the ID card reader for the login screen - Audio SW DFM v5.4 slide 44, "Swipe/Scan ID card to auto load login info". | Login | N/A | N/A |
| `Nova.Wpf.App/Views/Common/DynamicGridHelper.cs` | `DynamicGridHelper` | Attached behavior that generates WPF DataGrid columns dynamically from a collection of DynamicColumnSchema. | N/A | N/A | N/A |
| `Nova.Wpf.App/Views/Dialogs/AppDialogView.xaml` | `AppDialogView` | The layout of `AppDialogView` | N/A | N/A | N/A |
| `Nova.Wpf.App/Views/Dialogs/AppDialogView.xaml.cs` | `AppDialogView` | Code-behind of `AppDialogView` | N/A | implements `IDialogResultable` | N/A |
| `Nova.Wpf.App/Views/Dialogs/EarlyWarningWindow.cs` | `EarlyWarningWindow` | S17: the early-warning pop-up. | N/A | N/A | N/A |
| `Nova.Wpf.App/Views/Dialogs/GlueAlertWindow.xaml` | `GlueAlertWindow` | The layout of `GlueAlertWindow` | N/A | N/A | N/A |
| `Nova.Wpf.App/Views/Dialogs/GlueAlertWindow.xaml.cs` | `GlueAlertWindow` | One glue or nozzle alert (S2.4.4.4). | N/A | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Audio/AudioAlarmView.xaml` | `AudioAlarmView` | The layout of `AudioAlarmView` | N/A | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Audio/AudioAlarmView.xaml.cs` | `AudioAlarmView` | Code-behind for the Alarm page (DFM v5.4 slide 56). | N/A | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Audio/AudioConfigView.xaml` | `AudioConfigView` | The layout of `AudioConfigView` | N/A | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Audio/AudioConfigView.xaml.cs` | `AudioConfigView` | Code-behind for the Config page (DFM v5.4 slide 58). | N/A | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Audio/AudioDataView.xaml` | `AudioDataView` | The layout of `AudioDataView` | N/A | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Audio/AudioDataView.xaml.cs` | `AudioDataView` | Code-behind for the Data page (DFM v5.4 slides 59 and 60). | N/A | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Audio/AudioHomeView.xaml` | `AudioHomeView` | The layout of `AudioHomeView` | N/A | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Audio/AudioHomeView.xaml.cs` | `AudioHomeView` | Code-behind for the Audio/Home Home page (DFM v5.4 slides 43, 54, 55, 57). | N/A | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Audio/AudioSettingsView.xaml` | `AudioSettingsView` | The layout of `AudioSettingsView` | N/A | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Audio/AudioSettingsView.xaml.cs` | `AudioSettingsView` | Code-behind for the Setting page (DFM v5.4 slides 62 to 64). | N/A | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Audio/AudioVisionView.xaml` | `AudioVisionView` | The layout of `AudioVisionView` | N/A | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Audio/AudioVisionView.xaml.cs` | `AudioVisionView` | Code-behind for the Vision page (DFM v5.4 slide 61). | N/A | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Audio/CncTabView.xaml` | `CncTabView` | The layout of `CncTabView` | N/A | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Audio/CncTabView.xaml.cs` | `CncTabView` | Setting > CNC. A jog key jogs while it is held: pressed starts the jog, released, left or the pointer lost (another window, a dialog) releases it - both keys off. | N/A | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Audio/LogTabView.xaml` | `LogTabView` | The layout of `LogTabView` | N/A | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Audio/LogTabView.xaml.cs` | `LogTabView` | Code-behind of `LogTabView` | N/A | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Calibration/CalibrationDeviceView.xaml` | `CalibrationDeviceView` | The layout of `CalibrationDeviceView` | Config > Calibration | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Calibration/CalibrationDeviceView.xaml.cs` | `CalibrationDeviceView` | Code-behind of `CalibrationDeviceView` | Config > Calibration | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Calibration/CalibrationView.xaml` | `CalibrationView` | The layout of `CalibrationView` | Config > Calibration | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Calibration/CalibrationView.xaml.cs` | `CalibrationView` | Code-behind of `CalibrationView` | Config > Calibration | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Manual/AxisControlView.xaml` | `AxisControlView` | The layout of `AxisControlView` | Setting > Manual | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Manual/AxisControlView.xaml.cs` | `AxisControlView` | Code-behind of `AxisControlView` | Setting > Manual | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Manual/CameraControlView.xaml` | `CameraControlView` | The layout of `CameraControlView` | Setting > Manual | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Manual/CameraControlView.xaml.cs` | `CameraControlView` | Code-behind of `CameraControlView` | Setting > Manual | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Manual/ConsoleDeviceView.xaml` | `ConsoleDeviceView` | The layout of `ConsoleDeviceView` | Setting > Manual | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Manual/ConsoleDeviceView.xaml.cs` | `ConsoleDeviceView` | Code-behind of `ConsoleDeviceView` | Setting > Manual | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Manual/CylinderControlView.xaml` | `CylinderControlView` | The layout of `CylinderControlView` | Setting > Manual | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Manual/CylinderControlView.xaml.cs` | `CylinderControlView` | Code-behind of `CylinderControlView` | Setting > Manual | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Manual/ManualView.xaml` | `ManualView` | The layout of `ManualView` | Setting > Manual | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Manual/ManualView.xaml.cs` | `ManualView` | Code-behind of `ManualView` | Setting > Manual | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Manual/PlcDevicePanelView.xaml` | `PlcDevicePanelView` | The layout of `PlcDevicePanelView` | Setting > Manual | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Manual/PlcDevicePanelView.xaml.cs` | `PlcDevicePanelView` | The Manual tab of a third-party device (dispenser, weighing scale, vibration sensor). | Setting > Manual | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Manual/RobotControlView.xaml` | `RobotControlView` | The layout of `RobotControlView` | Setting > Manual | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Manual/RobotControlView.xaml.cs` | `RobotControlView` | Code-behind of `RobotControlView` | Setting > Manual | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Manual/StepperControlView.xaml` | `StepperControlView` | The layout of `StepperControlView` | Setting > Manual | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Manual/StepperControlView.xaml.cs` | `StepperControlView` | Code-behind of `StepperControlView` | Setting > Manual | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Manual/VacuumControlView.xaml` | `VacuumControlView` | The layout of `VacuumControlView` | Setting > Manual | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Manual/VacuumControlView.xaml.cs` | `VacuumControlView` | Code-behind of `VacuumControlView` | Setting > Manual | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Recipe/CNCRecipeView.xaml` | `CNCRecipeView` | The layout of `CNCRecipeView` | Config > Recipe | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Recipe/CNCRecipeView.xaml.cs` | `CNCRecipeView` | The CNC positions (Setting > CNC > Jog & Teach, Pre-Inspection, Post-Inspection). | Config > Recipe | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Recipe/GantryRecipeView.xaml` | `GantryRecipeView` | The layout of `GantryRecipeView` | Config > Recipe | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Recipe/GantryRecipeView.xaml.cs` | `GantryRecipeView` | Code-behind of `GantryRecipeView` | Config > Recipe | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Recipe/RecipeView.xaml` | `RecipeView` | The layout of `RecipeView` | Config > Recipe | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Recipe/RecipeView.xaml.cs` | `RecipeView` | Code-behind of `RecipeView` | Config > Recipe | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Recipe/RobotRecipeView.xaml` | `RobotRecipeView` | The layout of `RobotRecipeView` | Config > Recipe | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Recipe/RobotRecipeView.xaml.cs` | `RobotRecipeView` | Code-behind of `RobotRecipeView` | Config > Recipe | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Settings/AeLimitsView.xaml` | `AeLimitsView` | The layout of `AeLimitsView` | Config > Machine Configs | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Settings/AeLimitsView.xaml.cs` | `AeLimitsView` | Code-behind of `AeLimitsView` | Config > Machine Configs | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Settings/AxisConfigurationTableView.xaml` | `AxisConfigurationTableView` | The layout of `AxisConfigurationTableView` | Config > Machine Configs | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Settings/AxisConfigurationTableView.xaml.cs` | `AxisConfigurationTableView` | Code-behind of `AxisConfigurationTableView` | Config > Machine Configs | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Settings/AxisParametersView.xaml` | `AxisParametersView` | The layout of `AxisParametersView` | Config > Machine Configs | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Settings/AxisParametersView.xaml.cs` | `AxisParametersView` | Code-behind of `AxisParametersView` | Config > Machine Configs | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Settings/ConnectionGridView.xaml` | `ConnectionGridView` | The layout of `ConnectionGridView` | Config > Machine Configs | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Settings/ConnectionGridView.xaml.cs` | `ConnectionGridView` | Code-behind of `ConnectionGridView` | Config > Machine Configs | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Settings/DeviceSettingsView.xaml` | `DeviceSettingsView` | The layout of `DeviceSettingsView` | Config > Machine Configs | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Settings/DeviceSettingsView.xaml.cs` | `DeviceSettingsView` | Code-behind of `DeviceSettingsView` | Config > Machine Configs | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Settings/DigitalIoView.xaml` | `DigitalIoView` | The layout of `DigitalIoView` | Config > Machine Configs | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Settings/DigitalIoView.xaml.cs` | `DigitalIoView` | Code-behind of `DigitalIoView` | Config > Machine Configs | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Settings/SettingsGroupView.xaml` | `SettingsGroupView` | The layout of `SettingsGroupView` | Config > Machine Configs | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Settings/SettingsGroupView.xaml.cs` | `SettingsGroupView` | Code-behind of `SettingsGroupView` | Config > Machine Configs | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Settings/SettingsView.xaml` | `SettingsView` | The layout of `SettingsView` | Config > Machine Configs | N/A | N/A |
| `Nova.Wpf.App/Views/Pages/Settings/SettingsView.xaml.cs` | `SettingsView` | Code-behind of `SettingsView` | Config > Machine Configs | N/A | N/A |
| `Nova.Wpf.App/Views/Shells/AudioShellView.xaml` | `AudioShellView` | The layout of `AudioShellView` | Shell | N/A | N/A |
| `Nova.Wpf.App/Views/Shells/AudioShellView.xaml.cs` | `AudioShellView` | Code-behind for the Audio/Home indicator bar. | Shell | N/A | N/A |
| `Nova.Wpf.App/Views/Shells/AuthShellView.xaml` | `AuthShellView` | The layout of `AuthShellView` | Shell | N/A | N/A |
| `Nova.Wpf.App/Views/Shells/AuthShellView.xaml.cs` | `AuthShellView` | Code-behind of `AuthShellView` | Shell | N/A | N/A |

### 34.12 Nova.Wpf.UI

| File Path | Class Name | Purpose | Related Screen | Related Backend | TwinCAT Usage |
|---|---|---|---|---|---|
| `Nova.Wpf.UI/Assets/AudioIcons.cs` | `AudioIcons` | Resolves the icon artwork shipped with Audio SW DFM v5.4 to a cached ImageSource. | N/A | N/A | N/A |
| `Nova.Wpf.UI/Behaviors/AutoScroll.cs` | `AutoScroll` | Attached behaviour that keeps a ScrollViewer on its last line whenever its content grows, so the newest console response is always the one in view. | N/A | N/A | N/A |
| `Nova.Wpf.UI/Behaviors/DataGridStarColumns.cs` | `DataGridStarColumns` | Attached behaviour that keeps a DataGrid's star-sized columns sized when the grid starts out hidden. | N/A | N/A | N/A |
| `Nova.Wpf.UI/Behaviors/NumericInput.cs` | `NumericInput` | Attached behaviour that stops a TextBox ever holding something that is not a number. | N/A | N/A | N/A |
| `Nova.Wpf.UI/Components/AudioIcon.cs` | `AudioIcon` | Draws one piece of DFM icon artwork. | N/A | N/A | N/A |
| `Nova.Wpf.UI/Components/StatTile.xaml` | `StatTile` | The layout of `StatTile` | N/A | N/A | N/A |
| `Nova.Wpf.UI/Components/StatTile.xaml.cs` | `StatTile` | A labelled metric tile with an optional colored status dot. | N/A | N/A | N/A |
| `Nova.Wpf.UI/Components/StatusIndicator.xaml` | `StatusIndicator` | The layout of `StatusIndicator` | N/A | N/A | N/A |
| `Nova.Wpf.UI/Components/StatusIndicator.xaml.cs` | `StatusIndicator` | Read-only status light. IsActive=true → green "On" (live/connected); false → muted "Off" (not connected). | N/A | N/A | N/A |
| `Nova.Wpf.UI/Converters/HexToBrushConverter.cs` | `HexToBrushConverter` | No summary comment in the code; the name is the only description | N/A | implements `IValueConverter` | N/A |
| `Nova.Wpf.UI/Localization/LocalizationSource.cs` | `LocalizationSource` | The binding source every localized string in XAML points at. | N/A | implements `INotifyPropertyChanged` | N/A |
| `Nova.Wpf.UI/Localization/TrBindingExtension.cs` | `TrBindingExtension` | A {Binding} whose text is shown in the selected language: <TextBlock Text="{loc:TrBinding StatusText}"/> <TextBlock Text="{loc:TrBinding Count, StringFormat='{}{0} units'}"/> <TextBlock Text="{loc:TrBinding}"/> (the item itself... | N/A | N/A | N/A |
| `Nova.Wpf.UI/Localization/TrExtension.cs` | `TrExtension` | Markup extension for localized text: <TextBlock Text="{loc:Tr Settings_ShiftSettings}"/> <Button Content="{loc:Tr Common_Save}"/> <TextBlock Text="{loc:Tr Alarm_ActiveCount, StringFormat='({0})'}"/> It produces a one-way bindin... | N/A | N/A | N/A |
| `Nova.Wpf.UI/Resources/Logo.xaml` | `Logo` | The layout of `Logo` | N/A | N/A | N/A |
| `Nova.Wpf.UI/Resources/Logo.xaml.cs` | `Logo` | Code-behind of `Logo` | N/A | N/A | N/A |
| `Nova.Wpf.UI/Styles/AudioControls.xaml` | `(resource dictionary)` | Shared styles, colours or templates | N/A | N/A | N/A |
| `Nova.Wpf.UI/Styles/AudioTokens.xaml` | `(resource dictionary)` | Shared styles, colours or templates | N/A | N/A | N/A |
| `Nova.Wpf.UI/Styles/AudioTypography.xaml` | `(resource dictionary)` | Shared styles, colours or templates | N/A | N/A | N/A |
| `Nova.Wpf.UI/Styles/DesignSystem.xaml` | `(resource dictionary)` | Shared styles, colours or templates | N/A | N/A | N/A |
| `Nova.Wpf.UI/Styles/TabStyles.xaml` | `(resource dictionary)` | Shared styles, colours or templates | N/A | N/A | N/A |
| `Nova.Wpf.UI/Styles/ThemeResources.xaml` | `(resource dictionary)` | Shared styles, colours or templates | N/A | N/A | N/A |
| `Nova.Wpf.UI/Styles/Typography.xaml` | `(resource dictionary)` | Shared styles, colours or templates | N/A | N/A | N/A |
| `Nova.Wpf.UI/Themes/AudioPalette.xaml` | `(resource dictionary)` | Shared styles, colours or templates | N/A | N/A | N/A |
| `Nova.Wpf.UI/Themes/Generic.xaml` | `(resource dictionary)` | Shared styles, colours or templates | N/A | N/A | N/A |

### 34.13 Teal.Library.Contracts

| File Path | Class Name | Purpose | Related Screen | Related Backend | TwinCAT Usage |
|---|---|---|---|---|---|
| `Teal.Library.Contracts/Delegates/InterlockDelegate.cs` | `InterlockDelegate` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Teal.Library.Contracts/Enum/CommonCommunicateVariable.cs` | `CommonCommunicateVariable` | List of named values | N/A | N/A | N/A |
| `Teal.Library.Contracts/Enum/ContactType.cs` | `ContactType` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Teal.Library.Contracts/Enum/MotorType.cs` | `MotorType` | List of named values | N/A | N/A | N/A |
| `Teal.Library.Contracts/Enum/NetworkDeviceType.cs` | `NetworkDeviceType` | The kinds of device the machine talks to over TCP/IP rather than over I/O. | N/A | N/A | N/A |
| `Teal.Library.Contracts/Interfaces/IAxis.cs` | `IAxis` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Teal.Library.Contracts/Interfaces/ICard.cs` | `ICard` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Teal.Library.Contracts/Interfaces/ICylinder.cs` | `ICylinder` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Teal.Library.Contracts/Interfaces/IInputOutput.cs` | `IInputOutput` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Teal.Library.Contracts/Interfaces/IStepper.cs` | `IStepper` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Teal.Library.Contracts/Interfaces/IVacuum.cs` | `IVacuum` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Teal.Library.Contracts/Models/AxisEventArgs.cs` | `AxisEventArgs` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Teal.Library.Contracts/Models/AxisProperties.cs` | `AxisProperties` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Teal.Library.Contracts/Models/CardProperties.cs` | `CardProperties` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Teal.Library.Contracts/Models/CylinderProperties.cs` | `CylinderProperties` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Teal.Library.Contracts/Models/InterlockEventArgs.cs` | `InterlockEventArgs` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Teal.Library.Contracts/Models/InterlockResult.cs` | `InterlockResult` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Teal.Library.Contracts/Models/NetworkDeviceEventArgs.cs` | `NetworkDeviceEventArgs` | What a TCP/IP device reports - a payload it sent, or the reason a command failed. | N/A | N/A | N/A |
| `Teal.Library.Contracts/Models/NetworkDeviceProperties.cs` | `NetworkDeviceProperties` | Everything the library needs to bind a TCP/IP device (scanner, vision) to its PLC function block. | N/A | N/A | N/A |
| `Teal.Library.Contracts/Models/RobotIOPoint.cs` | `RobotIOPoint` | One point of a robot's I/O image, with the PLC member's name (a merged word is named without its _BYTE1 / _BYTE2). | N/A | N/A | N/A |
| `Teal.Library.Contracts/Models/RobotProperties.cs` | `RobotProperties` | A robot on EtherCAT. Its I/O image is the PLC's Robot{Id}_hw_IO_GVL (hwInputs, hwOutputs), and FB_RobotSD runs it as RobotGVL.Robots[Id]. | N/A | N/A | N/A |
| `Teal.Library.Contracts/Models/ScannerEventArgs.cs` | `ScannerEventArgs` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Teal.Library.Contracts/Models/ScannerProperties.cs` | `ScannerProperties` | A barcode scanner's binding to its PLC function block (FB_ScannerSD). | N/A | N/A | N/A |
| `Teal.Library.Contracts/Models/StepperProperties.cs` | `StepperProperties` | A stepper's properties. An I/O stepper runs at the speed its drive is set to, so there is no pulse, velocity or ramp to give it; an axis stepper (IsAxisEnabled) takes its velocity and ramps from the PLC's own parameters. | N/A | N/A | N/A |
| `Teal.Library.Contracts/Models/VacuumProperties.cs` | `VacuumProperties` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Teal.Library.Contracts/Models/VisionEventArgs.cs` | `VisionEventArgs` | No summary comment in the code; the name is the only description | N/A | N/A | N/A |
| `Teal.Library.Contracts/Models/VisionProperties.cs` | `VisionProperties` | A vision system's binding to its PLC function block (FB_VisionSD). | N/A | N/A | N/A |

### 34.14 Teal.Library.Cylinder

| File Path | Class Name | Purpose | Related Screen | Related Backend | TwinCAT Usage |
|---|---|---|---|---|---|
| `Teal.Library.Cylinder/Cylinder.cs` | `Cylinder` | A cylinder run by the PLC's FB_CylinderSD. | N/A | implements `ICylinder` | Through the Teal library |

### 34.15 Teal.Library.Logger

| File Path | Class Name | Purpose | Related Screen | Related Backend | TwinCAT Usage |
|---|---|---|---|---|---|
| `Teal.Library.Logger/CustomLog.cs` | `CustomLog` | One custom log for one kind of data: pass the whole model, one row is written. static readonly CustomLog<ProductionLogModel> ProductionLog = new CustomLog<ProductionLogModel>("ProductionLogger", "ProductionTarget"); ProductionL... | N/A | implements `ICustomLog` | N/A |
| `Teal.Library.Logger/LogType.cs` | `LogType` | LogType to idenfiy the type of errors | N/A | N/A | N/A |
| `Teal.Library.Logger/Logger.cs` | `Logger` | Application-wide logging helpers: error, alarm, machine and cycle time logs, plus the on-screen log queue. | N/A | N/A | N/A |

### 34.16 Teal.Library.Servo

| File Path | Class Name | Purpose | Related Screen | Related Backend | TwinCAT Usage |
|---|---|---|---|---|---|
| `Teal.Library.Servo/AxisServo.cs` | `AxisServo` | A servo axis run by the PLC's FB_ServoSD. | N/A | implements `IAxis` | Through the Teal library |

### 34.17 Teal.Library.Stepper

| File Path | Class Name | Purpose | Related Screen | Related Backend | TwinCAT Usage |
|---|---|---|---|---|---|
| `Teal.Library.Stepper/AxisStepper.cs` | `AxisStepper` | A stepper driven as an EL7062 axis: the PLC's FB_Stepper_EL7062 (MC_Power, MC_Jog, MC_MoveVelocity, MC_Stop). | N/A | implements `IStepper` | Through the Teal library |
| `Teal.Library.Stepper/IOStepper.cs` | `IOStepper` | A stepper driven through I/O (conveyor style): the PLC's FB_StepperSD with config.baxisstepper FALSE. | N/A | implements `IStepper` | Through the Teal library |

### 34.18 Teal.Library.TcpIp

| File Path | Class Name | Purpose | Related Screen | Related Backend | TwinCAT Usage |
|---|---|---|---|---|---|
| `Teal.Library.TcpIp/Scanner.cs` | `Scanner` | A barcode scanner (typeScnFB, FB_ScannerSD). | N/A | N/A | Through the Teal library |
| `Teal.Library.TcpIp/SocketDevice.cs` | `SocketDevice` | A device the PLC reaches over a TCP socket and sends a command string to - the scanner and the vision. typeScnFB and typeVisionFB declare the same trigger bit, reply string and socket alarms, so they are read here once. | N/A | N/A | Through the Teal library |
| `Teal.Library.TcpIp/TcpDevice.cs` | `TcpDevice` | A scanner or vision. The PLC owns the connection to the device; this class only sets the PLC's HMI command bits (hmicmd) and reads back what the PLC reports (status, alarm, out). | N/A | N/A | Through the Teal library |
| `Teal.Library.TcpIp/TcpDeviceFactory.cs` | `TcpDeviceFactory` | Turns a device's properties into the object behind it, so the Connect, Disconnect and Trigger buttons work on one TcpDevice whatever was selected. | N/A | N/A | Through the Teal library |
| `Teal.Library.TcpIp/Vision.cs` | `Vision` | A vision system (typeVisionFB, FB_VisionSD). | N/A | N/A | Through the Teal library |

### 34.19 Teal.Library.Twincat

| File Path | Class Name | Purpose | Related Screen | Related Backend | TwinCAT Usage |
|---|---|---|---|---|---|
| `Teal.Library.Twincat/RobotHwIO.cs` | `typeRobotFBHwInputs` | The robot's inputs, as the PLC declares them (typeRobotFBHwInputs, Robot{Id}_hw_IO_GVL.hwInputs AT %I*): the same members in the same order, one byte each. | N/A | N/A | Through the Teal library |
| `Teal.Library.Twincat/TwincatCard.cs` | `TwincatCard` | One of the two IO arrays and what the card has learnt about it. | N/A | implements `ICard`, `IInputOutput` | ADS directly |
| `Teal.Library.Twincat/TwincatRobot.cs` | `TwincatRobot` | A robot on EtherCAT. Its I/O image is the PLC's Robot{Id}_hw_IO_GVL: hwInputs (typeRobotFBHwInputs) and hwOutputs (typeRobotFBHwOutputs). | N/A | N/A | Through the Teal library |

### 34.20 Teal.Library.Vacuum

| File Path | Class Name | Purpose | Related Screen | Related Backend | TwinCAT Usage |
|---|---|---|---|---|---|
| `Teal.Library.Vacuum/Vacuum.cs` | `Vacuum` | A vacuum run by the PLC's FB_VacuumSD. | N/A | implements `IVacuum` | Through the Teal library |

### 34.90 The most important classes in detail

Methods, properties and users of the ViewModels and services with real logic. "Used by" lists files that mention the class or its interface.

| Class | Constructor needs | Public methods | Public properties (first 12) | Used by |
|---|---|---|---|---|
| `CardManager` | nothing | `LoadCard`, `InitializeCards` | `Card` | `ConfigGlobalClass` |
| `DIDO` | nothing | `LoadConfig`, `WriteOPS`, `ReadDI`, `ReadDO` | none | none |
| `DeviceObjects` | nothing | `Create` | none | `App.xaml`, `CCDObjects`, `CylinderObjects`, `RobotObjects`, `ScannerObjects`, `ServoObjects` and 3 more |
| `FiveAxisCalibration` | `IAxisService`, `ICncAxisProvider`, `IFiveAxisMotion` | `Start`, `Stop`, `StopAndWait`, `Reset` | `Settings`, `IsRunning`, `Message`, `IsDone`, `IsError`, `Result` | `App.xaml`, `FiveAxisCalibrationTab`, `FiveAxisMaths`, `FiveAxisTeach` |
| `AccessControlSettings` | nothing | `Clone` | `AccessControlWithMes`, `ProjectCode`, `ProjectCodes`, `AutomaticSignOutMinutes`, `CmFunctionPrefixes`, `AppleFunctionPrefixes` | `AccessControlAdmin`, `AccessControlTabViewModel`, `IAccessControlAdmin`, `MesAccessControlService` |
| `CncAxisStatus` | nothing | none | `Index`, `Name`, `CommandVelocity`, `ActualVelocity`, `CommandPositionPcs`, `ActualPositionPcs`, `TargetPositionPcs`, `DistanceToGoPcs`, `CommandPositionAcs`, `ActualPositionAcs`, `TargetPositionAcs`, `State` and 16 more | `CncRows`, `ICncChannelService`, `TwincatCncChannelService` |
| `CncChannelStatus` | nothing | none | `Channel`, `Ready`, `CycleHold`, `Resetting`, `CycleRunning`, `ErrorState`, `AutoModeActive`, `MdiModeActive`, `JogModeActive`, `ReferenceModeActive`, `ActiveMode`, `ProgrammedFeed` and 14 more | `CncChannelViewModel`, `ICncChannelService`, `TwincatCncChannelService`, `TwincatFiveAxisMotion` |
| `DfmMaintenanceChecklistCatalog` | nothing | `ForInterval`, `AllCloned` | `SampleItems` | `IMaintenanceChecklistService`, `MaintenanceChecklistTabViewModel` |
| `GantryConsumables` | nothing | `Clone` | `Gantry`, `ValveModel`, `ValveSn`, `ValveChanged`, `ValveUnitsProduced`, `ValveCycles`, `ValveDispenseSeconds`, `NozzleSn`, `NozzleChanged`, `ValveInternalSn`, `NozzleMaintainHours`, `NozzleRemainingHours` and 5 more | `AudioHomeViewModel.Dashboard`, `GluePotLifePoller`, `HiveUnitDataBuilder`, `IConsumableStore`, `JsonConsumableStore`, `PlannedDowntimeProcedures` and 3 more |
| `StationProfile` | nothing | `Clone`, `HardwareTypeOf` | `Site`, `Line`, `Station`, `MachineNumber`, `Language`, `ProductType`, `Vendor`, `SoftwareVersion`, `MainSoftwarePath`, `MachineLogPath`, `HiveLogPath`, `RemoteQualification` and 2 more | `AudioHomeViewModel`, `AudioSettingsViewModel`, `AudioShellViewModel`, `IStationProfileService`, `JsonStationProfileService`, `MainWindowViewModel` and 5 more |
| `UiLanguage` | nothing | `Point`, `SpecLimit`, `Text` | `Service`, `Descriptions` | `AlarmPopupHost`, `App.xaml`, `AudioAlarmViewModel`, `AudioConfigViewModel`, `AudioHomeViewModel.Dashboard`, `AudioRows` and 1 more |
| `AlarmMonitor` | `PlcAlarmReader`, `IAlarmHistoryRepository` | `GetActiveAlarms`, `Start`, `Stop`, `Dispose` | none | `AlarmLogRepository`, `App.xaml`, `HiveService`, `IAlarmLogRepository` |
| `AlarmTracker` | nothing | `AddOpenAlarms`, `Compare` | `ActiveAlarms` | `AlarmMonitor` |
| `PlcAlarmReader` | `IPlcConnection` | `Start`, `Stop`, `Dispose` | `AlarmListSymbol` | `AlarmMonitor`, `App.xaml`, `PlcSubscriptions` |
| `PlcSubscriptions` | `IPlcConnection` | `Watch`, `Follow`, `IsFollowed`, `TryGet`, `IsMissing`, `Start`, `Stop`, `Dispose` | `IsLive`, `NotLiveReason`, `Address`, `Type`, `Settings`, `Generation`, `Symbol` | `App.xaml`, `AuditResultWatcher`, `FiveAxisCalibrationTab`, `HiveService`, `HmiDisplayStatus`, `ITwincatStatusSource` and 29 more |
| `AuditSession` | `DateTime` | `Describe` | `Code`, `Analysis`, `Repeatability`, `TestNumber`, `TestSn`, `Mode`, `OperatorIndex`, `TestSeriesId`, `UnitsTested`, `Round`, `IsFinished`, `FailedBecause` and 4 more | `AuditResultWatcher`, `HiveService`, `HiveStatePrompt`, `PlannedDowntimeProcedures` |
| `NgStatistics` | `HiveService` | `Start`, `Dispose`, `UnitFinished` | `PerGantry`, `ConsecutiveLimit`, `TotalLimit`, `Scopes`, `Tripped`, `Consecutive`, `Total`, `LastSerial`, `Recent` | `App.xaml`, `PlcUnitDoneWatcher`, `RmsPackageApplier` |
| `PlannedDowntimeProcedures` | `IAccessControlService`, `IConsumableStore`, `IMesClient`, `HiveService` | `HasProcedure`, `Run`, `CheckChangedNozzlesAsync` | `IsMesConfigured`, `Checked`, `MaintainHours`, `RemainingHours` | `App.xaml`, `HiveStatePrompt`, `NozzleHealthGuard` |
| `HiveClient` | `HiveSettings` | `LastQueuedStateOf`, `Start`, `Stop`, `Dispose`, `Send`, `SendUnit`, `SendError`, `Describe` | `LastQueuedState`, `Kind`, `Json`, `Created`, `State`, `Sequence`, `Files` | `HiveLogStateHistory`, `HiveService` |
| `HiveLinkStatus` | `HiveSettings` | `Refresh`, `Dispose` | `Name`, `State`, `Detail` | `App.xaml`, `AudioHomeViewModel`, `AudioHomeViewModel.Sensors`, `HiveControl`, `IServiceLinkStatus` |
| `HivePayload` | nothing | `Time`, `MachineState`, `MachineData`, `ErrorData` | none | `HiveClient`, `HiveUnitDataBuilder` |
| `HiveUnitData` | nothing | none | `UnitSn`, `IsAudit`, `IsDryRun`, `Pass`, `InputTime`, `OutputTime`, `Serials`, `Data`, `Limits`, `BlobFiles` | `AuditResultWatcher`, `HiveClient`, `HivePayload`, `HiveService`, `HiveUnitDataBuilder`, `PlcUnitDoneWatcher` and 1 more |
| `LatestHiveStateFile` | nothing | `Read`, `Save` | none | `HiveService` |
| `PlcMachineStateReader` | `PlcSubscriptions` | `Start`, `Stop`, `Dispose` | none | `HiveService` |
| `PlcSequenceFlags` | `PlcSubscriptions`, `Action` | `Start`, `Stop`, `Dispose` | none | `HiveService` |
| `PlcUnitReader` | `PlcSubscriptions` | `Start`, `Stop`, `Dispose` | none | `HiveService`, `HiveSettings`, `HiveStateMachine` |
| `HiveControl` | `HiveService`, `HiveLinkStatus` | `SetEnabled`, `SetDryRun`, `Dispose` | `IsAvailable`, `IsEnabled`, `DisabledNote`, `IsDryRunEnabled`, `CurrentState`, `CurrentDowntimeCode`, `DryRunUnavailableReason`, `HiveEnabled`, `Note` | `App.xaml`, `AudioSettingsViewModel`, `AudioShellViewModel`, `HiveControlTabViewModel`, `HiveSettings`, `IHiveControl` and 4 more |
| `HiveErrorCodes` | nothing | `Load`, `Lookup`, `Find`, `Others` | none | `AlarmTextLocalizer`, `App.xaml`, `HashKeyGuard`, `HiveErrorCodeCatalog`, `HiveSequenceTracker`, `HiveService` and 3 more |
| `HiveLogStateHistory` | nothing | `GetStateChangesAsync` | none | `App.xaml`, `AudioHomeViewModel`, `HealthStateHistory`, `IHiveStateHistory`, `MasterDatabase` |
| `Entry` | `RobotIOType` | `Value` | `IsDown`, `Error`, `Name`, `Type` | none |
| `HiveSequenceTracker` | `SequenceMachineFamily`, `Func` | `SequenceOfModule`, `IsDegraded`, `AlarmStarted`, `AlarmEnded`, `SetDisabled`, `SetWorkaround`, `WhyCannotProcess`, `OverallChanged`, `Settle` | `IsDown`, `Error`, `IsActive`, `DegradedSequences` | `HivePayload`, `HiveService` |
| `HiveService` | `HiveSettings`, `AlarmMonitor`, `PlcSubscriptions` | `ErrorFor`, `Start`, `Stop`, `Dispose`, `UnitEntered`, `SetManualScreenActive`, `StartAudit`, `NextAuditOperator`, `StartAuditFinalTen`, `FinishAudit`, `FailAudit`, `ContinueAudit`, `UnitProcessed`, `SendUnit` and 1 more | `IsSuspended`, `LastGlueWeighingManual`, `CurrentState`, `RootError`, `Settings`, `Audit`, `DebugUnits`, `HmiStopRequested` | `AlarmPopupHost`, `App.xaml`, `AuditResultWatcher`, `DryRunLogToHive`, `HashKeyGuard`, `HiveControl` and 9 more |
| `HiveSettings` | nothing | none | `Enabled`, `GatewayUrl`, `MachineType`, `SoftwareVersion`, `MainSoftwareHash`, `ReadHashKeys`, `Sequence`, `SequenceSerial`, `SequenceParallel`, `IsMultiSequence`, `Sequences`, `MachineFamily` and 9 more | `AlarmPopupHost`, `App.xaml`, `HiveClient`, `HiveLinkStatus`, `HivePayload`, `HiveService` and 1 more |
| `HiveStateMachine` | `DateTime` | `MachineStateChanged`, `Resume`, `AlarmStarted`, `UnitEntered`, `CheckIdle`, `CheckManualChange`, `IsPlanned` | `CurrentState`, `FollowsUnits`, `LastGlueWeighingManual`, `RootError` | `AuditResultWatcher`, `HashKeyGuard`, `HiveControl`, `HiveSequenceTracker`, `HiveService`, `HiveSettings` and 6 more |
| `DfmManualDowntimeProvider` | nothing | `GetErrorTypes`, `GetComponents`, `GetSubComponents`, `GetCategories`, `GetReasons`, `ToHiveError` | `DefaultErrorTypes`, `DefaultComponents`, `DefaultSubComponents`, `HasHierarchy`, `SupportsSixStepWizard` | `App.xaml`, `HiveStatePrompt`, `ManualDowntimeCatalog`, `ManualDowntimeDialog.xaml` |
| `JsonManualDowntimeReasonProvider` | nothing | `GetErrorTypes`, `GetComponents`, `GetSubComponents`, `GetCategories`, `GetReasons`, `ToHiveError` | `HasHierarchy`, `SupportsSixStepWizard` | `App.xaml`, `HiveStatePrompt`, `ManualDowntimeCatalog`, `ManualDowntimeDialog.xaml` |
| `LoginViewModel` | `IAccessControlService`, `IAppSession`, `IAccessLog` | `SubmitCardAsync`, `Clear`, `CancelVerificationCommand` | `TerminalName`, `SoftwareType`, `Prompt`, `HasResult`, `OperatorName`, `AccessLevelText`, `FunctionTeam`, `ErrorMessage`, `IsBusy`, `IsAwaitingVerification` | `App.xaml`, `AuthShellViewModel`, `LoginView.xaml` |
| `AudioAlarmViewModel` | `IAppSession`, `IAlarmLogRepository`, `ICsvExportService`, `IDialogService`, `IErrorCodeCatalog` | `OnNavigatedTo` | `PageName`, `DowntimeTop10`, `AlarmRows`, `QueryCommand`, `SaveCommand`, `StartTime`, `EndTime`, `IsBusy`, `StatusText`, `DowntimePieSeries`, `DurationSeries`, `DurationXAxes` and 1 more | `App.xaml` |
| `AudioConfigViewModel` | `IAppSession`, `IMachineSettingsService`, `IDialogService`, `PageViewModel` | `OnNavigatedTo`, `OnNavigatedFrom` | `PageName`, `Sections`, `SpecLimits`, `CanEditSpecLimits`, `CanSaveSpecLimits`, `EditCommand`, `SaveCommand`, `CancelCommand`, `SelectedSection`, `IsEditing`, `SpecLimitsStatus` | `App.xaml` |
| `CalibrationDeviceViewModel` | `IConnectionStatusService`, `IRobotIOService` | `Refresh`, `Activate`, `Deactivate`, `Dispose` | `Title`, `Icon`, `Hint`, `Devices`, `HasDevices`, `SummaryText` | `CalibrationViewModel` |
| `CalibrationViewModel` | `IDialogService`, `IMachineOrchestrator`, `IConnectionStatusService`, `IRobotIOService` | `OnNavigatedTo`, `OnNavigatedFrom` | `PageName`, `Tabs`, `IsManualHeld`, `CanHoldManual`, `MachineState`, `SelectedTab` | `App.xaml` |
| `ConfigDescriptionTabViewModel` | `IDescriptionService`, `ILocalizationService`, `IDialogService` | `OnShown`, `OnHidden`, `ClearSearchCommand`, `EditCommand`, `SaveCommand`, `CancelCommand`, `ReloadCommand` | `Title`, `Rows`, `Sources`, `Languages`, `Types`, `IsAvailable`, `CanStartEdit`, `IsReadOnlyMode`, `SelectedSource`, `SelectedLanguage`, `SelectedType`, `SearchText` and 4 more | `AudioSettingsViewModel` |
| `LocalizationEditorTabViewModel` | `ILocalizationEditorService`, `ILocalizationService`, `IDialogService` | `OnShown`, `OnHidden`, `ClearSearchCommand`, `EditCommand`, `SaveCommand`, `CancelCommand`, `ReloadCommand` | `Title`, `Rows`, `Languages`, `IsAvailable`, `CanStartEdit`, `IsReadOnlyMode`, `SelectedLanguage`, `SearchText`, `ShowUntranslatedOnly`, `IsEditing`, `StatusText` | `AudioSettingsViewModel` |
| `AeLimitsViewModel` | `AeLimitKind`, `IMachineSettingsService`, `IDialogService`, `ICsvExportService` | `CancelEdit`, `ClearSearchCommand`, `ClearFilterCommand`, `EditCommand`, `SaveCommand`, `FilterCommand`, `ExportCommand` | `Title`, `Columns`, `Rows`, `CanEdit`, `IsReadOnlyMode`, `FilterColumns`, `SearchText`, `IsEditing`, `RangeText`, `IsFilterVisible`, `FilterColumn`, `FilterText` | `SettingsViewModel` |
| `AxisConfigurationTableViewModel` | `IMachineSettingsService`, `IDialogService` | `CancelEdit`, `EditCommand`, `SaveCommand` | `Title`, `Columns`, `Rows`, `CanEdit`, `IsReadOnlyMode`, `IsEditing` | `AxisConfigurationViewModel` |
| `AxisConfigurationViewModel` | `IMachineSettingsService`, `IDialogService` | none | `Title`, `Table`, `TcpCcd`, `TcpRobot`, `TcpScanner`, `TcpSfcPdca`, `Serial`, `Tabs`, `SelectedTab` | `SettingsViewModel` |
| `ConnectionGridViewModel` | `IMachineSettingsService`, `IDialogService`, `ConnectionGridKind` | `CancelEdit`, `EditCommand`, `SaveCommand` | `Title`, `Icon`, `Col1Header`, `Col2Header`, `Col3Header`, `Columns`, `Rows`, `CanEdit`, `IsReadOnlyMode`, `IsEditing` | `AxisConfigurationViewModel` |
| `DeviceSettingsViewModel` | `IMachineContext`, `IMachineOrchestrator`, `IDialogService`, `IMachineModeLink` | `SelectModeCommand`, `EditCommand`, `SaveCommand` | `Title`, `Modes`, `Bypasses`, `MaintenanceStations`, `CanEdit`, `IsEditing`, `IsMaintenanceSelected`, `IsSaving`, `PlcStatusText`, `IsPlcLive` | `SettingsViewModel` |
| `DigitalIoViewModel` | `IDigitalIOService` | `Activate`, `Deactivate`, `ClearInputSearchCommand`, `ClearOutputSearchCommand`, `ToggleOutputCommand` | `Title`, `Inputs`, `Outputs`, `InputSearch`, `OutputSearch`, `ActiveCountText`, `ForcedCountText` | `SettingsViewModel` |
| `SettingsViewModel` | `IDialogService`, `IMachineSettingsService`, `IDigitalIOService`, `IMachineContext` | `OnNavigatedTo`, `OnNavigatedFrom` | `PageName`, `Tabs`, `SelectedTab` | `App.xaml` |
| `CNCRecipeViewModel` | `IRecipeService`, `IDialogService`, `IAxisService`, `IAxisMonitorService`, `IPlcRecipeService`, `IMachineOrchestrator` | `SelectPlcChannel`, `Activate`, `Deactivate`, `CancelEdit`, `ReloadRecipe`, `OpenCncHmiCommand`, `EditCommand`, `TeachCommand`, `SaveCommand`, `JogPositiveCommand`, `JogNegativeCommand`, `StopJogCommand` | `Title`, `Channels`, `RecipeName`, `Axes`, `ShownAxes`, `LiveGroups`, `X1`, `Y1`, `Z1`, `X2`, `Z2`, `Columns` and 10 more | `App.xaml`, `CNCRecipeView.xaml`, `CncInspectionViewModels`, `CncTabViewModel` |
| `GantryRecipeViewModel` | `IRecipeService`, `IDialogService`, `IAxisService`, `IAxisMonitorService`, `ILoadCellMonitorService`, `IPlcRecipeService`, `IMachineOrchestrator` | `Activate`, `Deactivate`, `CancelEdit`, `ReloadRecipe`, `EditCommand`, `SaveCommand`, `MoveCommand`, `StopCommand`, `MoveSelectedRowCommand`, `TeachSelectedRowCommand`, `JogXPositiveCommand`, `JogXNegativeCommand`, `JogYPositiveCommand`, `JogYNegativeCommand` and 5 more | `Title`, `GantryModules`, `Columns`, `Rows`, `AxisGroups`, `CanEdit`, `IsReadOnlyMode`, `Axes`, `MotionModes`, `LoadCells`, `SelectedGantryModule`, `SelectedRow` and 17 more | `GantryRecipeView.xaml`, `RecipeViewModel` |
| `RecipeViewModel` | `IRecipeService`, `IDialogService`, `IAxisService`, `IAxisMonitorService`, `ILoadCellMonitorService`, `IPlcRecipeService`, `IMachineOrchestrator`, `IRmsSyncService` | `OnNavigatedTo`, `OnNavigatedFrom` | `PageName`, `Tabs`, `SelectedTab` | `App.xaml` |
| `RobotRecipeViewModel` | `IRecipeService`, `IDialogService`, `IPlcRecipeService` | `LoadData`, `CancelEdit`, `ReloadRecipe`, `EditCommand`, `SaveCommand` | `Title`, `Columns`, `Rows`, `CanEdit`, `IsReadOnlyMode`, `SelectedRow`, `IsEditing` | `RecipeViewModel` |
| `AudioDataViewModel` | `IAppSession`, `IProductionRepository`, `ICsvExportService`, `IDialogService`, `IDispenserDataService`, `IAccessLog`, `ICoordinateDataSource` | `OnNavigatedTo`, `CancelWeighingSettingsCommand`, `SaveWeighingSettingsAsyncCommand`, `CancelGlueControlCommand`, `SaveGlueControlAsyncCommand` | `IsAxisView`, `AxisProducts`, `AxisStations`, `AxisPoints`, `AxisNames`, `AxisRows`, `AxisSummaries`, `GluePaths`, `GlueWeighings`, `RegressionGantries`, `WeighingFrequencyText`, `WeighingTimesText` and 105 more | `App.xaml`, `PlcUnitDoneWatcher`, `TwincatDispenserDataService` |
| `AudioHomeViewModel` | `IAppSession`, `IMachineOrchestrator`, `IStationProfileService`, `IConnectionStatusService`, `ILogFolderService`, `IDialogService`, `INavigationService`, `IProductionRepository`, `IAlarmLogRepository`, `IHiveStateHistory`, `IMachineSettingsService`, `IParameterValueSource`, `IDispenserDataService`, `ISensorService`, `IAccessLog`, `IErrorCodeCatalog` | `OnNavigatedTo`, `OnNavigatedFrom`, `OpenSensorDashboardCommand`, `CloseSensorDashboardCommand`, `ToggleSensorAsyncCommand`, `OpenMachineLogCommand`, `OpenHiveLogCommand`, `OpenMainSoftwarePathCommand`, `ShowDataPageCommand`, `ShowAlarmPageCommand` | `ErrorStatistics`, `IoSummary`, `Parameters`, `Links`, `IsDashboardVisible`, `IsSensorDashboardVisible`, `SensorGroups`, `UnitLocations`, `Devices`, `HasSensorService`, `SensorAccessNote`, `PageName` and 23 more | `App.xaml`, `AudioHomeView.xaml` |
| `AxisControlViewModel` | `IAxisService`, `IAxisMonitorService`, `IDialogService`, `IMachineSettingsService` | `Activate`, `Deactivate`, `ClearErrorCommand`, `MoveCommand`, `StopCommand`, `HomeCommand`, `HomeStopCommand`, `PointToPointMoveCommand`, `PointToPointStopCommand`, `JogForwardStartCommand`, `JogReverseStartCommand`, `JogStopCommand`, `ContinuousForwardCommand`, `ContinuousReverseCommand` and 1 more | `MaxIterations`, `MaxIterationDigits`, `MaxPosition`, `MaxWaitSeconds`, `Axes`, `VelocityHint`, `HomeVelocityHint`, `IterationHint`, `IterationDigits`, `DeviceStatus`, `AxisParameters`, `CanChangeAxis` and 21 more | `App.xaml`, `AxisControlView.xaml`, `ManualViewModel` |
| `CameraControlViewModel` | `ICommDeviceService`, `IConnectionStatusService` | `Activate`, `Deactivate`, `ConnectDeviceCommand`, `TriggerCaptureCommand`, `DisconnectCommand`, `RefreshResponseCommand` | `Devices`, `Console`, `CanConnect`, `StatusText`, `IsConnected`, `SelectedDevice`, `SendCommand` | `ManualViewModel` |
| `ConsoleDeviceViewModel` | nothing | `Activate`, `Deactivate`, `ConnectDeviceCommand`, `TriggerCommand`, `DisconnectCommand`, `RefreshResponseCommand` | `Devices`, `Console`, `CanConnect`, `StatusText`, `SelectorCaption`, `SendCaption`, `DeviceCaption`, `TriggerLabel`, `TriggerIcon`, `SelectedDevice`, `IsConnected`, `SendCommand` | `CameraControlViewModel`, `ConsoleDeviceItem`, `ScannerControlViewModel`, `SfcPdcaControlViewModel` |
| `CylinderControlViewModel` | `ICylinderService`, `IDigitalIOService` | `Activate`, `Deactivate` | `Cylinders`, `TotalCount`, `ExtendedCount`, `RetractedCount` | `ManualViewModel` |
| `ManualViewModel` | `IAxisService`, `IAxisMonitorService`, `IStepperService`, `IDigitalIOService`, `ICylinderService`, `IVacuumService`, `ICommDeviceService`, `IActiveAlarmService` | `OnNavigatedTo`, `OnNavigatedFrom` | `PageName`, `Tabs`, `Log`, `SelectedTab` | `App.xaml`, `AudioSettingsViewModel`, `ManualTabViewModel` |
| `RobotControlViewModel` | `IRobotIOService` | `Activate`, `Deactivate`, `ToggleOutputCommand` | `RobotUnits`, `StatusText`, `DigitalInputs`, `InputValues`, `DigitalOutputs`, `OutputValues`, `SelectedRobot`, `IsConnected` | `ManualViewModel` |
| `StepperControlViewModel` | `IStepperService`, `IAxisMonitorService`, `IDialogService` | `Activate`, `Deactivate`, `ForwardCommand`, `ReverseCommand`, `StopCommand`, `ResetAlarmCommand` | `Motors`, `DeviceStatus`, `SelectedMotor`, `Speed`, `MaxSpeed`, `ActualSpeed`, `StatusText`, `IsEnabled` | `ManualViewModel` |
| `PlcDevicePanelViewModel` | nothing | `Activate`, `Deactivate` | `Key`, `Text`, `IsCaution`, `Devices`, `IsAvailable`, `UnavailableText`, `Indicators`, `ReadingGroups`, `LeftReadingGroups`, `RightReadingGroups`, `SettingGroups`, `PlainSettingGroups` and 16 more | `ThirdPartyDeviceViewModels` |
| `ChillerControlViewModel` | `IPlcDeviceService`, `IDialogService` | none | `SelectorCaption` | `ManualViewModel`, `ThirdPartyDeviceViewModels` |
| `DispenserControlViewModel` | `IPlcDeviceService`, `IDialogService` | none | `SelectorCaption` | `ManualViewModel`, `ThirdPartyDeviceViewModels` |
| `LaserControlViewModel` | `IPlcDeviceService`, `IDialogService` | none | `SelectorCaption` | `ManualViewModel`, `ThirdPartyDeviceViewModels` |
| `VibrationSensorControlViewModel` | `IPlcDeviceService`, `IDialogService` | none | `SelectorCaption` | `ManualViewModel`, `ThirdPartyDeviceViewModels` |
| `WeighingScaleControlViewModel` | `IPlcDeviceService`, `IDialogService` | none | `SelectorCaption` | `ManualViewModel`, `ThirdPartyDeviceViewModels` |
| `VacuumControlViewModel` | `IVacuumService`, `IDigitalIOService` | `Activate`, `Deactivate` | `Units`, `SelectedUnit` | `ManualViewModel` |
| `VacuumUnitViewModel` | `IVacuum` | `FollowStatus`, `RefreshFromHardware`, `SetVacuumCommand`, `SetOffCommand`, `SetBlowCommand` | `Name`, `FeedbackAddress`, `IsVacuum`, `IsOff`, `IsBlow`, `FeedbackActive`, `Mode` | `VacuumControlViewModel` |
| `AudioSettingsViewModel` | `IAppSession`, `IStationProfileService`, `IMachineIdentityService`, `IDialogService`, `IAccessControlAdmin`, `IAccessControlService`, `IFileDialogService`, `IAccessLog`, `IConsumableStore`, `IHiveControl`, `IBadgePrompt`, `IPictureQuantityCheck`, `IHashKeyService`, `IMesClient`, `IPdataMappingService`, `IHomingService`, `IMachineOrchestrator`, `ILocalizationService` | `OnNavigatedTo`, `OnNavigatedFrom` | `PageName`, `Sites`, `Lines`, `Stations`, `Languages`, `MachineNumbers`, `ProductTypes`, `CanEditIdentity`, `CanEditLanguage`, `AccessHint`, `RemoteQualificationOff`, `HardwareRows` and 51 more | `App.xaml`, `SettingsViewModel` |
| `AccessControlTabViewModel` | `IAccessControlAdmin`, `IAccessControlService`, `IFileDialogService`, `IDialogService`, `IAppSession`, `IAccessLog` | `OnShown`, `OnHidden` | `Title`, `IsAvailable`, `TerminalName`, `SoftwareType`, `Rows`, `Levels`, `SoftwareTypes`, `Organizations`, `IsReadOnly`, `EditCommand`, `SaveCommand`, `CancelCommand` and 19 more | `AudioSettingsViewModel` |
| `CncChannelViewModel` | `ICncChannelService`, `IDialogService`, `IMachineOrchestrator` | `ShowChannel`, `Activate`, `Deactivate`, `JogPressAsync`, `JogReleaseAsync`, `Dispose`, `MoveCommand`, `StopCommand`, `ClearErrorCommand`, `ToggleAxisEnableCommand`, `ApplyFeedOverrideCommand`, `WriteProgramPathCommand`, `MoveAbsoluteCommand`, `MoveRelativeCommand` and 4 more | `IsAvailable`, `UnavailableReason`, `Channel`, `HasStatus`, `StatusText`, `ActiveModeText`, `Modes`, `Axes`, `MCodes`, `VeVariables`, `DeviceStatus`, `ChipMachineManual` and 32 more | `CncTabView.xaml`, `CncTabViewModel` |
| `CncTabViewModel` | `ICncChannelService`, `IDialogService`, `IMachineOrchestrator`, `CNCRecipeViewModel`, `IRecipeService`, `CncPreInspectionViewModel`, `CncPostInspectionViewModel` | `OnShown`, `OnHidden` | `Title`, `Channel`, `Positions`, `HasPositions`, `PreInspection`, `PostInspection`, `CanChangeChannel`, `Views`, `IsControlView`, `IsAxesView`, `IsMCodesView`, `IsVeView` and 6 more | `App.xaml`, `AudioSettingsViewModel`, `CNCRecipeViewModel`, `CncTabView.xaml` |
| `DoorLockTabViewModel` | `IDigitalIOService`, `IDialogService`, `IAppSession`, `IAccessLog` | `OnShown`, `OnHidden` | `Title`, `Rows`, `IsPresent`, `Note`, `LockCommand`, `UnlockCommand`, `LockAllCommand`, `UnlockAllCommand`, `IsBusy` | `AudioSettingsViewModel` |
| `EarlyWarningTabViewModel` | `IEarlyWarning`, `IDialogService`, `IAppSession`, `IAccessLog` | `OnShown` | `Title`, `IsPresent`, `IsAvailable`, `AvailabilityNote`, `IsDisabled`, `StateText`, `CardNote`, `TestCommand`, `ResetCommand`, `TerminalName`, `SerialNumber`, `RequestBody` and 2 more | `AudioSettingsViewModel` |
| `HashKeyTabViewModel` | `IHashKeyService`, `IMesClient`, `IBadgePrompt`, `IFileDialogService`, `IDialogService`, `IAppSession`, `IAccessLog` | `OnShown`, `OnHidden` | `Title`, `IsAvailable`, `Rows`, `VisibleRows`, `VerifiedBy`, `MesNote`, `VerifyCommand`, `RefreshCommand`, `ExportCommand`, `CancelCommand`, `UploadCommand`, `EditPathsCommand` and 7 more | `AudioSettingsViewModel` |
| `HiveControlTabViewModel` | `IHiveControl`, `IBadgePrompt`, `IDialogService`, `IAppSession`, `IAccessLog` | `OnShown` | `Title`, `DisableReasons`, `IsAvailable`, `IsHiveEnabled`, `HiveStatus`, `IsDryRunEnabled`, `DryRunStatus`, `DryRunButtonText`, `DisableCommand`, `EnableCommand`, `ToggleDryRunCommand`, `AccessHint` and 1 more | `AudioSettingsViewModel` |
| `LogContentViewModel` | `IRunningLogService`, `IActiveAlarmService` | `Dispose` | `RunningLog`, `ActiveAlarms`, `HasAlarms`, `MachineControls` | `LogTabViewModel`, `ManualViewModel` |
| `MaintenanceChecklistTabViewModel` | `IMaintenanceChecklistService`, `IMaintenanceChecklistStore`, `IDialogService`, `IAppSession`, `IAccessLog`, `IMaintenanceChecklistTransport`, `IHiveControl`, `IBadgePrompt` | `OnShown`, `Dispose`, `RefreshState` | `Title`, `IsAvailable`, `IsMesConfigured`, `InMaintenanceDowntime`, `ShowMesActions`, `IsItemsEditable`, `Intervals`, `Items`, `Submissions`, `MesTransportNote`, `SelectedIntervalSummary`, `CanSubmit` and 20 more | `AudioSettingsViewModel` |
| `MaintenanceTabViewModel` | `IMaintenanceStore`, `IMesClient`, `IHiveControl`, `ICsvExportService`, `IDialogService`, `IAppSession`, `IAccessLog`, `IStationProfileService`, `Func` | `OnShown`, `OnHidden`, `Dispose` | `Title`, `IsAvailable`, `Fixtures`, `Rows`, `IsTable`, `IsReadOnly`, `SelectedRow`, `CanSubmit`, `InMaintenanceDowntime`, `ShowEdit`, `Note`, `OpenFixtureCommand` and 11 more | `AudioSettingsViewModel` |
| `ManualTabViewModel` | `PageViewModel`, `IHomingService`, `IMachineOrchestrator`, `IDialogService`, `IAppSession`, `IAccessLog` | `OnShown`, `OnHidden`, `Dispose`, `HomeMachineCommand`, `ResetMachineCommand` | `Title`, `Gui`, `HasGui`, `HasHoming`, `HomingCaption`, `HomingTooltip`, `CanHome`, `HasReset`, `IsHoming` | `AudioSettingsViewModel`, `LogContentViewModel`, `ManualViewModel` |
| `PdataMappingTabViewModel` | `IPdataMappingService`, `IDialogService`, `IAppSession`, `IAccessLog` | `OnShown`, `OnHidden`, `IsSnField` | `Title`, `IsAvailable`, `Fields`, `Rows`, `Machines`, `IsReadOnly`, `AccessHint`, `EditCommand`, `SaveCommand`, `CancelCommand`, `PreviewCommand`, `ClearAllCommand` and 7 more | `AudioSettingsViewModel` |
| `PictureQtyTabViewModel` | `IPictureQuantityCheck`, `IBadgePrompt`, `IDialogService`, `IAppSession`, `IAccessLog` | `OnShown`, `OnHidden` | `Title`, `IsAvailable`, `DispensingEnabled`, `DispensingValue`, `DispensingText`, `LastChange`, `IsCheckEnabled`, `CanSwitchCheck`, `CheckEnabledText`, `LimitsText`, `RecordFolder`, `Records` and 8 more | `AudioSettingsViewModel` |
| `RmsTabViewModel` | `IRmsSyncService`, `IRmsSettingsStore`, `IRmsLog`, `IHiveControl`, `IMachineOrchestrator`, `ILogFolderService`, `IDialogService`, `IAppSession`, `IAccessLog` | `OnShown`, `OnHidden`, `Dispose` | `Title`, `IsAvailable`, `IsReadOnly`, `TerminalName`, `SaveCommand`, `RevertCommand`, `SyncCommand`, `OpenLogCommand`, `IsEnabled`, `ServerUrl`, `LocalFirmwareVersion`, `RecipeFolder` and 8 more | `App.xaml`, `AudioSettingsViewModel` |
| `RunningLogViewModel` | `IRunningLogService` | `Dispose` | `Logs`, `IsEmpty` | `LogContentViewModel` |
| `ValveModelTabViewModel` | `IConsumableStore`, `IDialogService`, `IAppSession`, `IAccessLog` | `OnShown`, `OnHidden` | `Title`, `Gantries`, `SaveCommand`, `RevertCommand`, `AccessHint`, `IsDirty` | `AudioSettingsViewModel` |
| `AudioPageViewModel` | nothing | none | `AccessLevel`, `IsLoggedIn`, `CanEdit`, `CanEditCritical` | `AudioAlarmViewModel`, `AudioConfigViewModel`, `AudioDataViewModel`, `AudioHomeViewModel`, `AudioSettingsViewModel`, `AudioVisionViewModel` |
| `AudioVisionViewModel` | `IAppSession`, `ICcdImageSource` | `SelectTileCommand` | `PageName`, `Tiles`, `TileCount`, `TileColumns`, `HasSelection`, `SourceText`, `SelectedTile` | `App.xaml` |
| `AudioShellViewModel` | `INavigationService`, `IAppSession`, `IMachineOrchestrator`, `IStationProfileService`, `IDialogService`, `IActiveAlarmService`, `IHiveStatePrompt`, `IHomingService`, `IRmsSyncService`, `IHiveControl` | `ChangeUserCommand`, `LogOutCommand`, `ChangeHiveStateCommand`, `NavigateCommand` | `NavItems`, `HasSku`, `AccessLevelAsset`, `AccessLevelTooltip`, `HiveStateAsset`, `IsDowntime`, `CanChangeHiveState`, `RunningIconState`, `PausedIconState`, `StoppedIconState`, `StartMachineCommand`, `PauseMachineCommand` and 8 more | `App.xaml`, `AudioShellView.xaml`, `MainWindowViewModel` |
| `MainWindowViewModel` | `IAppSession`, `AuthShellViewModel`, `AudioShellViewModel`, `INavigationService`, `IStationProfileService`, `IHomingService` | `Receive` | `CurrentView`, `WindowTitle` | `App.xaml`, `MainWindow.xaml`, `ShowLoginMessage` |
| `CameraNeedleCalibration` | `TwincatPlcConnection`, `CalibrationSymbols`, `IDialogService` | `CancelEdit`, `Error`, `Group`, `Point`, `Number`, `Integer`, `Flag` | `Heading`, `Stations`, `SelectedStation`, `IsEditing`, `IsLocked`, `FileError`, `HasFileError`, `EditButton`, `CancelButton`, `SaveButton`, `CanPressEdit`, `CanPressSave` | `App.xaml`, `CameraNeedleView.xaml` |
| `FiveAxisCalibrationTab` | `FiveAxisCalibration`, `TwincatFiveAxisMotion`, `TwincatPlcConnection`, `PlcSubscriptions`, `IDialogService` | `StopOnExit`, `Activate`, `Deactivate`, `CancelEdit`, `Text`, `HasAny`, `Station`, `Number`, `Flag` | `Heading`, `Stations`, `SelectedStation`, `IsEditing`, `IsLocked`, `FileError`, `HasFileError`, `PlateSpacingText`, `ImageWidthText`, `ImageHeightText`, `StatusText`, `StatusColour` and 13 more | `App.xaml`, `FiveAxisView.xaml` |
| `NeedleModuleCalibration` | `TwincatPlcConnection`, `CalibrationSymbols`, `IDialogService` | `CancelEdit`, `Number`, `Integer`, `Flag` | `Heading`, `Stations`, `SelectedStation`, `IsEditing`, `IsLocked`, `FileError`, `HasFileError`, `EditButton`, `CancelButton`, `SaveButton`, `CanPressEdit`, `CanPressSave` | `App.xaml`, `NeedleModuleView.xaml` |
| `AccessControlAdmin` | nothing | `SaveSettings`, `LoadRecords`, `SaveRecords`, `ImportCsv`, `ExportCsv` | `Settings`, `IsMesAvailable` | `AccessControlTabViewModel`, `App.xaml`, `AudioSettingsViewModel`, `IAccessControlAdmin`, `IdleLogoutService`, `MesAccessControlService` and 1 more |
| `AppSession` | nothing | `Login`, `CompleteVerification`, `Logout` | `IsLoggedIn`, `UserName`, `Level`, `Function`, `Organization`, `CardUid`, `IsVerified`, `LoginTime`, `Role` | `AccessControlTabViewModel`, `App.xaml`, `AudioAlarmViewModel`, `AudioConfigViewModel`, `AudioDataViewModel`, `AudioHomeViewModel` and 25 more |
| `IdleLogoutService` | `IAppSession`, `IAccessLog`, `IAccessControlAdmin` | `Start`, `Stop`, `Dispose` | none | `App.xaml` |
| `JsonAccessControlService` | nothing | `CheckAccessAsync`, `CheckApproverAsync`, `ToLevel` | `TerminalName`, `SoftwareType` | `AccessControlAdmin`, `AccessControlTabViewModel`, `AlarmPopup.xaml`, `AlarmPopupHost`, `App.xaml`, `AudioSettingsViewModel` and 10 more |
| `MesAccessControlService` | `IMesClient`, `IAccessControlAdmin`, `Func` | `CheckAccessAsync`, `CheckApproverAsync`, `NotifySignOutAsync` | `TerminalName`, `SoftwareType` | `AccessControlTabViewModel`, `AlarmPopup.xaml`, `AlarmPopupHost`, `App.xaml`, `AudioSettingsViewModel`, `BadgePrompt` and 9 more |
| `RoutedAccessControlService` | `JsonAccessControlService`, `MesAccessControlService`, `IAccessControlAdmin`, `IAppSession` | `CheckAccessAsync`, `CheckApproverAsync` | `TerminalName`, `SoftwareType` | `AccessControlTabViewModel`, `AlarmPopup.xaml`, `AlarmPopupHost`, `App.xaml`, `AudioSettingsViewModel`, `BadgePrompt` and 9 more |
| `MesClient` | nothing | `PostMachineStateAsync`, `Dispose` | `IsConfigured`, `TerminalName` | `App.xaml`, `AudioSettingsViewModel`, `EarlyWarningService`, `GluePotLifePoller`, `GlueWarningMonitor`, `HashKeyGuard` and 8 more |
| `CncHmiLauncher` | nothing | `Resolve`, `Launch` | `ExePath`, `IsInstalled` | `App.xaml`, `CNCRecipeViewModel`, `CncInspectionViewModels`, `ICncHmiLauncher` |
| `ConnectionStatusService` | `ICommDeviceService`, `Func` | `Read`, `Start`, `Stop`, `Dispose` | none | `App.xaml`, `AudioHomeViewModel`, `AudioHomeViewModel.Sensors`, `CalibrationDeviceViewModel`, `CalibrationViewModel`, `CameraControlViewModel` and 5 more |
| `DigitalInputLoadCellMonitorService` | `IDigitalIOService` | `ReadAll`, `Start`, `Stop`, `Dispose`, `ToSnapshot` | `ComponentId`, `Aliases`, `ResolvedInputName`, `Value` | `App.xaml`, `GantryRecipeViewModel`, `ILoadCellMonitorService`, `RecipeViewModel` |
| `FolderCcdImageSource` | nothing | `Newest`, `Dispose` | `Description` | `App.xaml`, `AudioVisionViewModel`, `ICcdImageSource` |
| `EarlyWarningService` | `IMesClient`, `INavigationService`, `Action` | `UnitPassed`, `SetPopupEnabled`, `TestAsync` | `IsAvailable`, `IsPopupEnabled`, `NeedsCard`, `TerminalName` | `App.xaml`, `AudioSettingsViewModel`, `EarlyWarningTabViewModel`, `IEarlyWarning` |
| `GluePotLifePoller` | `IMesClient`, `IConsumableStore` | `Start`, `Dispose`, `HoursLeft`, `TryParseHours` | `GlueSn`, `Hours`, `At` | `App.xaml`, `TwincatDispenserDataService` |
| `GlueWarningMonitor` | `IDispenserDataService`, `IBadgePrompt`, `IMesClient`, `Func`, `Action` | `Start`, `Stop`, `Dispose` | `Title`, `Message`, `Detail`, `Critical` | `App.xaml` |
| `HashKeyGuard` | `HiveService`, `IHashKeyService`, `IMesClient` | `Start`, `Dispose`, `CheckAsync` | none | `App.xaml` |
| `HashKeyService` | `IMesClient`, `Func` | `SavePaths`, `ReadAll`, `ExportCsv`, `UploadToMesAsync`, `CheckWithMesAsync` | `Definitions`, `Paths`, `Latest` | `App.xaml`, `AudioSettingsViewModel`, `HashKeyGuard`, `HashKeyTabViewModel`, `IHashKeyService` |
| `JsonMaintenanceChecklistStore` | nothing | `SaveSubmission`, `MarkIntervalCompleted`, `MarkReminderSent` | `Current` | `App.xaml`, `AudioSettingsViewModel`, `IMaintenanceChecklistService`, `MaintenanceChecklistService`, `MaintenanceChecklistTabViewModel`, `MaintenanceReminder` |
| `MaintenanceChecklistService` | `IMaintenanceChecklistStore`, `IMaintenanceChecklistTransport`, `IParameterValueSource`, `Func` | `EvaluateDueIntervals`, `ShouldSendHourlyReminder`, `Validate`, `HasActiveSubmission` | `IsConfigured` | `App.xaml`, `AudioSettingsViewModel`, `IMaintenanceChecklistService`, `MaintenanceChecklistTabViewModel`, `MaintenanceReminder` |
| `MaintenanceReminder` | `IMaintenanceChecklistService`, `IMaintenanceChecklistStore`, `IDialogService` | `Start`, `Dispose` | none | `App.xaml` |
| `MesMaintenanceChecklistTransport` | `IMesClient` | none | `IsConfigured` | `App.xaml`, `AudioSettingsViewModel`, `IMaintenanceChecklistService`, `MaintenanceChecklistService`, `MaintenanceChecklistTabViewModel` |
| `MesStateReporter` | `HiveService`, `IMesClient`, `Func` | `Start`, `Dispose` | none | `App.xaml` |
| `NozzleHealthGuard` | `HiveService`, `PlannedDowntimeProcedures` | `Start`, `Dispose`, `CheckAsync` | none | `App.xaml`, `TwincatDispenserDataService` |
| `PictureQuantityCheck` | `IMachineSettingsService`, `Action` | `SetCheckEnabled`, `EnableDispensing`, `ReportUnit`, `Recent` | `DispensingEnabled`, `LastChange`, `IsCheckEnabled`, `RecordFolder`, `LimitsText`, `CheckDisabled` | `App.xaml`, `AudioHomeViewModel`, `AudioSettingsViewModel`, `IPictureQuantityCheck`, `PictureQtyTabViewModel`, `UnitImagePackager` |
| `UnitImagePackager` | `IPictureQuantityCheck`, `IStationProfileService`, `Func` | `Attach` | `UnavailableReason` | `App.xaml` |
| `ValveSerialMonitor` | `HiveService`, `IConsumableStore`, `Func` | `Start`, `Dispose`, `Check` | `CheckedGantries`, `IsAvailable` | `App.xaml` |
| `AlarmTextLocalizer` | nothing | `Translate` | none | `WpfLocalizationService` |
| `CalendarLanguageFix` | nothing | `Apply` | none | `App.xaml`, `HandyControlEnglishStrings` |
| `DescriptionFile` | nothing | `ColumnFor`, `ReadAll`, `Get`, `Save` | `Path` | `WpfDescriptionService` |
| `HandyControlEnglishStrings` | nothing | `Apply`, `GetString` | none | `App.xaml` |
| `UiTextTranslator` | nothing | `Reset`, `Translate` | none | `AlarmTextLocalizer`, `WpfLocalizationService` |
| `WpfDescriptionService` | `ILocalizationService` | `PointName`, `SpecLimitName`, `FilePathOf`, `Load`, `Save` | `Sources` | `App.xaml`, `AudioSettingsViewModel`, `ConfigDescriptionTabViewModel`, `IDescriptionService`, `UiLanguage` |
| `WpfLocalizationEditorService` | nothing | `Load`, `Save` | `EditableLanguages` | `App.xaml`, `AudioSettingsViewModel`, `ILocalizationEditorService`, `LocalizationEditorTabViewModel` |
| `WpfLocalizationService` | `IStationProfileService` | `Get`, `GetDefault`, `Translate`, `TranslateAlarm`, `Apply`, `ToCulture` | `CurrentCulture`, `IsTranslated`, `Available` | `App.xaml`, `AudioSettingsViewModel`, `ConfigDescriptionTabViewModel`, `ILocalizationEditorService`, `ILocalizationService`, `LocalizationEditorTabViewModel` and 3 more |
| `FileAccessLog` | `ILogFolderService` | `LoginAttempt`, `VerificationCompleted`, `Logout`, `Action` | none | `AccessControlTabViewModel`, `App.xaml`, `AudioDataViewModel`, `AudioHomeViewModel`, `AudioSettingsViewModel`, `DoorLockTabViewModel` and 13 more |
| `MachineHealthRecorder` | `PlcSubscriptions` | `Start`, `Stop`, `Dispose` | none | `App.xaml`, `HealthStateHistory` |
| `MachineRecordStore` | nothing | `Append`, `Query`, `Number`, `ParseNumber`, `Field` | `Folder` | `App.xaml`, `AudioDataViewModel.Glue`, `PlcUnitDoneWatcher`, `TwincatDispenserDataService` |
| `RunningLogService` | nothing | `Start`, `Stop`, `Dispose` | none | `App.xaml`, `IAccessLog`, `IRunningLogService`, `LogContentViewModel`, `ManualViewModel`, `RunningLogViewModel` |
| `WindowsLogFolderService` | nothing | `OpenLogFolder`, `OpenFolder` | `LogFolderPath`, `FolderExists` | `App.xaml`, `AudioHomeViewModel`, `FileAccessLog`, `ILogFolderService`, `RmsTabViewModel` |
| `HttpRmsTransport` | `Func`, `IRmsLog` | `Dispose` | `IsConfigured` | `App.xaml`, `IRmsSyncService`, `RmsSyncService` |
| `JsonRmsSettingsStore` | `RmsSettings` | `Save` | `Current` | `App.xaml`, `IRmsSyncService`, `RmsSyncService`, `RmsTabViewModel` |
| `JsonRmsStateStore` | nothing | `Save` | `Current` | `App.xaml`, `IRmsSyncService`, `RmsSyncService` |
| `RmsLog` | nothing | `Write` | `Folder`, `Recent` | `App.xaml`, `HttpRmsTransport`, `IRmsSyncService`, `RmsSyncService`, `RmsTabViewModel` |
| `RmsPackageApplier` | nothing | `IsProtectedOrLocalPath`, `IsExplicitlyGlobalPath` | none | `App.xaml`, `RmsSyncService` |
| `RmsSyncService` | `IRmsSettingsStore`, `IRmsStateStore`, `RmsPackageApplier`, `IRmsTransport`, `IRmsLog`, `Func`, `Action` | none | `IsConfigured`, `IsEnabled`, `CurrentState`, `LocalState` | `App.xaml`, `AudioShellViewModel`, `CNCRecipeViewModel`, `CncInspectionViewModels`, `IRmsSyncService`, `RecipeViewModel` and 1 more |
| `ConfigFileMachineIdentityService` | nothing | none | `MachineName`, `SoftwareVersion`, `MachineVersion`, `DisplayVersion` | `App.xaml`, `AudioSettingsViewModel`, `IMachineIdentityService`, `JsonStationProfileService` |
| `CsvExportService` | `IDialogService` | `Export` | none | `AeLimitsViewModel`, `App.xaml`, `AudioAlarmViewModel`, `AudioDataViewModel`, `AudioSettingsViewModel`, `ICsvExportService` and 2 more |
| `GantryRecipeFile` | nothing | `Find`, `Expected`, `Read`, `Write`, `CellName` | none | `JsonRecipeService`, `RmsPackageApplier` |
| `JsonConsumableStore` | nothing | `SaveGantry`, `SaveMaterials` | `Gantries`, `ValveModels`, `Materials`, `MaterialNames` | `App.xaml`, `AudioHomeViewModel`, `AudioSettingsViewModel`, `GluePotLifePoller`, `HiveUnitDataBuilder`, `IConsumableStore` and 4 more |
| `JsonMachineSettingsService` | `IAppSession` | `LoadAxisParametersDynamic`, `LoadAxisParameters`, `SaveAxisParametersDynamic`, `LoadTcpConnectionsDynamic`, `LoadTcpConnections`, `SaveTcpConnectionsDynamic`, `SaveTcpConnections`, `LoadSerialPortsDynamic`, `LoadSerialPorts`, `SaveSerialPortsDynamic`, `SaveSerialPorts`, `LoadVisionSettingsDynamic`, `LoadVisionSettings`, `SaveVisionSettingsDynamic` and 5 more | `RowIdentity`, `Parameter`, `OldValue`, `NewValue` | `AeLimitsViewModel`, `App.xaml`, `AudioConfigViewModel`, `AudioHomeViewModel`, `AxisConfigurationViewModel`, `AxisControlViewModel` and 7 more |
| `JsonMaintenanceStore` | nothing | `Save`, `Remove` | `Fixtures`, `Items` | `App.xaml`, `AudioSettingsViewModel`, `IMaintenanceStore`, `MaintenanceTabViewModel` |
| `GridRowDto` | nothing | `ToDictionary`, `From` | none | `JsonPdataMappingService` |
| `JsonPdataMappingService` | `IDialogService`, `IFileDialogService` | `GetAvailableFields`, `GetMachineNames`, `LoadMachineConfig`, `SaveMachineConfig`, `SaveQueryTemplate`, `ImportFieldNamesFromCsv`, `ToDictionary`, `From` | `Fields`, `Pdata`, `GridRows`, `Query` | `App.xaml`, `AudioSettingsViewModel`, `IPdataMappingService`, `PdataMappingTabViewModel` |
| `JsonRecipeService` | `IAppSession` | `GetGantryModules`, `GetGantryModuleDefinition`, `LoadGantryPositions`, `LoadGantryRecipeDynamic`, `SaveGantryRecipeDynamic`, `GetAxisSpeedLimits`, `LoadRobotRecipeDynamic`, `LoadRobotRecipe`, `SaveRobotRecipeDynamic`, `SaveRobotRecipe`, `LoadCncRecipe`, `SaveCncRecipe`, `LoadCncInspectionRecipe`, `SaveCncInspectionRecipe` | `Channels`, `RowIdentity`, `Parameter`, `OldValue`, `NewValue` | `App.xaml`, `CNCRecipeViewModel`, `CncInspectionViewModels`, `CncTabViewModel`, `GantryRecipeViewModel`, `IPlcRecipeService` and 4 more |
| `JsonStationProfileService` | nothing | `Save`, `ComputeMainSoftwareHash` | `Current`, `Sites`, `Lines`, `Stations`, `Languages`, `MachineNumbers`, `HardwareSubsystems`, `Hardware`, `Subsystem`, `Types` | `App.xaml`, `AudioHomeViewModel`, `AudioSettingsViewModel`, `AudioShellViewModel`, `IStationProfileService`, `MainWindowViewModel` and 3 more |
| `TwincatFiveAxisMotion` | `ICncChannelService`, `CncSymbols`, `IMachineOrchestrator` | `ReadPose`, `MoveAsync`, `StopAsync` | `IsAvailable`, `UnavailableReason` | `App.xaml`, `FiveAxisCalibration`, `FiveAxisCalibrationTab` |
| `PlcValues` | nothing | `Read`, `Number`, `Flag`, `Text`, `ToPlc` | none | `App.xaml`, `AuditResultWatcher`, `HiveUnitDataBuilder`, `PlcUnitDoneWatcher`, `TwincatDispenserDataService` |
| `TwincatPlcConnection` | `TwincatCard` | `Connect`, `SymbolExists`, `SymbolSize`, `SymbolTypeName`, `ReadSymbol`, `WriteSymbol`, `ReadBytes`, `WriteBytes`, `Dispose` | `Card`, `Client`, `SyncRoot`, `AmsNetId`, `Port`, `Address`, `LastError`, `IsConnected` | `App.xaml`, `AuditResultWatcher`, `CameraNeedleCalibration`, `FiveAxisCalibrationTab`, `HiveUnitDataBuilder`, `HmiDisplayStatus` and 27 more |
| `TwincatDispenserDataService` | `TwincatPlcConnection`, `PlcSubscriptions`, `GlueSymbols`, `IConsumableStore`, `MachineRecordStore`, `Func`, `IGlueDataRepository` | `Start`, `GetGlueWeighingsAsync`, `GetGlueRegressionsAsync`, `GetGlueCartridgesAsync`, `GetNozzleHealthAsync`, `GetSavedHealthAsync`, `GetWeighingSettingsAsync`, `SaveWeighingSettingsAsync`, `GetGlueControlSettingsAsync`, `SaveGlueControlSettingsAsync` | `Weighing`, `GlueControl`, `At` | `App.xaml`, `AudioDataViewModel`, `AudioDataViewModel.Glue`, `AudioDataViewModel.Health`, `AudioHomeViewModel`, `GlueWarningMonitor` and 2 more |
| `TwincatParameterValueSource` | `PlcSubscriptions`, `ICollection` | `ReadAsync` | `MappedCount` | `App.xaml`, `AudioHomeViewModel`, `IParameterValueSource`, `MaintenanceChecklistService` |
| `TwincatPlcDeviceService` | `TwincatPlcConnection`, `PlcSubscriptions`, `DeviceBlockSymbols` | `Has`, `Follow`, `TryGetFlag`, `TryGetNumber`, `TryGetText`, `PulseAsync`, `SetFlagAsync`, `WriteAsync`, `Dispose` | `Devices`, `IsAvailable`, `UnavailableReason`, `IsLive`, `NotLiveReason` | `IPlcDeviceService`, `PlcDevicePanelViewModel`, `ThirdPartyDeviceViewModels` |
| `VibrationWarningMonitor` | `PlcSubscriptions`, `DeviceBlockSymbols`, `IDialogService`, `Func` | `Start`, `Stop`, `Dispose` | `IsAvailable`, `IsCaution`, `LastShown`, `NamePath`, `StationPath`, `Path`, `Index`, `Sensor`, `Condition`, `IsOn` | `App.xaml` |
| `TwincatAxisAdapter` | `AxisServo`, `TwincatPlcConnection`, `PlcSubscriptions`, `Type` | `FollowStatus`, `EnableAsync`, `DisableAsync`, `ResetAsync`, `StopAsync`, `MoveAbsAsync`, `MoveRelAsync`, `HomeAsync`, `JogStartAsync`, `JogStopAsync`, `ReadStatus` | `ComponentId`, `WatchedSymbols`, `IsHomed`, `SupportsPositioning` | `App.xaml`, `AxisControlViewModel`, `AxisService`, `AxisServo`, `AxisStatusSnapshot`, `CNCRecipeViewModel` and 18 more |
| `TwincatAxisMonitorService` | `PlcSubscriptions` | `Start`, `Stop`, `Dispose` | `Read`, `Library` | `App.xaml`, `AxisControlViewModel`, `CNCRecipeViewModel`, `CncInspectionViewModels`, `GantryRecipeViewModel`, `IAxisMonitorService` and 3 more |
| `TwincatCncAxisAdapter` | `TwincatPlcConnection`, `PlcSubscriptions`, `CncSymbols`, `ICncChannelService` | `IdOf`, `FollowStatus`, `ReadStatus`, `EnableAsync`, `DisableAsync`, `ResetAsync`, `StopAsync`, `MoveAbsAsync`, `MoveRelAsync`, `HomeAsync`, `JogStartAsync`, `JogStopAsync` | `ComponentId`, `WatchedSymbols`, `IsHomed`, `SupportsPositioning` | `App.xaml`, `AxisControlViewModel`, `AxisService`, `AxisServo`, `AxisStatusSnapshot`, `CNCRecipeViewModel` and 17 more |
| `TwincatCncChannelService` | `TwincatPlcConnection`, `PlcSubscriptions`, `CncSymbols` | `FollowStatus`, `ReadStatus`, `StopAxesAsync`, `ClearAxisErrorAsync`, `ModeText`, `ResetAsync`, `CycleStartAsync`, `CycleStopAsync`, `SetFeedOverrideAsync`, `ReadFeedOverrideAsync`, `WriteProgramPathAsync`, `WriteMdiProgramAsync`, `JogStartAsync`, `JogStopAsync` and 3 more | `IsAvailable`, `UnavailableReason`, `Channels`, `MCodeFirst`, `MCodeLast`, `VeFirst`, `VeLast`, `AxisControlUnavailableReason` | `App.xaml`, `CncChannelViewModel`, `CncTabViewModel`, `FiveAxisCalibration`, `FiveAxisSettings`, `ICncChannelService` and 2 more |
| `TwincatCylinderAdapter` | `TealCylinder`, `TwincatPlcConnection`, `PlcSubscriptions`, `Type` | `FollowStatus`, `ExtendAsync`, `RetractAsync`, `StopAsync`, `ReadStatus` | `ComponentId`, `CylinderName`, `ExtendOutputAddress`, `RetractOutputAddress`, `ExtendSenseAddresses`, `RetractSenseAddresses`, `WatchedSymbols` | `App.xaml`, `Cylinder`, `CylinderItemViewModel`, `CylinderObjects`, `CylinderService`, `ICylinder` and 11 more |
| `DisplayCheck` | `TwincatPlcConnection`, `Type` | `Check`, `Report` | `Connected` | `TwincatDevices` |
| `TwincatDevices` | nothing | `CreateSteppers`, `CreateCylinders`, `CreateVacuums`, `CreateAxes`, `CreateRobots`, `Check`, `Report` | `Connected` | `App.xaml` |
| `TwincatStepperAdapter` | `IOStepper`, `TwincatPlcConnection`, `PlcSubscriptions`, `Type`, `IoStepperSymbols` | `FollowStatus`, `EnableAsync`, `DisableAsync`, `ReadSpeedAsync`, `ForwardAsync`, `ReverseAsync`, `StopAsync`, `ResetAlarmAsync`, `StopOnExit`, `ReadStatus` | `ComponentId`, `WatchedSymbols`, `IsAxisBased`, `EnableUnavailableReason`, `MaxSpeed` | `App.xaml`, `AxisStepper`, `ILibraryStatusSource`, `IOStepper`, `IStepper`, `IStepperService` and 12 more |
| `TwincatTcpDeviceAdapter` | `TcpDevice`, `TwincatPlcConnection`, `PlcSubscriptions`, `Type` | `Connect`, `ConnectAsync`, `Disconnect`, `Send`, `SendAsync`, `ClearBufferData` | `Name`, `ComponentId`, `WatchedSymbols`, `IsConnected` | `App.xaml`, `CameraControlViewModel`, `CcdDeviceViewModel`, `ConsoleDeviceViewModel`, `ICommDeviceService`, `INetworkProtocol` and 9 more |
| `TwincatVacuumAdapter` | `TealVacuum`, `TwincatPlcConnection`, `PlcSubscriptions`, `Type` | `FollowStatus`, `VacuumOnAsync`, `BlowOnAsync`, `OffAsync`, `ReadStatus` | `ComponentId`, `VacuumName`, `FeedbackAddress`, `WatchedSymbols` | `App.xaml`, `ILibraryStatusSource`, `ITwincatStatusSource`, `IVacuum`, `IVacuumService`, `TwincatAxisAdapter` and 11 more |
| `HmiDisplayStatus` | `PlcSubscriptions`, `TwincatPlcConnection`, `Type`, `Action` | `Follow`, `Watch`, `TryRead`, `Dispose` | `Symbol`, `WatchedSymbols`, `HasLibraryStatus` | `TwincatAxisAdapter`, `TwincatCylinderAdapter`, `TwincatStepperAdapter`, `TwincatTcpDeviceAdapter`, `TwincatVacuumAdapter` |
| `HmiDisplays` | nothing | `SymbolOf`, `Resolve` | none | `App.xaml`, `HmiDisplayStatus`, `TwincatDevices` |
| `TwincatDeviceIOService` | `TwincatPlcConnection`, `PlcSubscriptions` | `ReadInputs`, `ReadOutputs`, `ReadInput`, `ReadOutput`, `WriteOutputAsync`, `GetAllInputs`, `FollowStatus`, `Start`, `Stop`, `Dispose` | none | `App.xaml`, `AudioSettingsViewModel`, `CylinderControlViewModel`, `DigitalInputLoadCellMonitorService`, `DigitalIoViewModel`, `DoorLockTabViewModel` and 6 more |
| `TwincatRobotIOService` | `TwincatPlcConnection` | `Read`, `WriteOutputAsync`, `FollowStatus`, `Dispose` | `Robots` | `App.xaml`, `CalibrationDeviceViewModel`, `CalibrationViewModel`, `ICommDeviceService`, `IRobotIOService`, `ManualViewModel` and 1 more |
| `TwincatSensorService` | `IDigitalIOService`, `PlcSubscriptions`, `TwincatPlcConnection`, `SensorDisableSymbols` | `FollowStatus`, `ReadSensors`, `ReadLocations`, `SetDisabledAsync`, `Dispose` | `Sensors`, `Locations`, `Id`, `Name`, `Location`, `IsCritical`, `Input`, `InputPoint`, `DisableSymbol` | `App.xaml`, `AudioHomeViewModel`, `ISensorService` |
| `PlcCustomLogBridge` | `TwincatPlcConnection`, `PlcSubscriptions`, `IReadOnlyDictionary`, `Action` | `Start`, `Stop`, `Dispose`, `ReadLayout` | `CountSymbol` | `App.xaml`, `CustomLogs`, `ProductionLogRecorder` |
| `PlcSequenceLog` | `PlcSubscriptions` | `Start`, `Stop`, `Dispose` | none | `App.xaml` |
| `TwincatHmiHeartbeat` | `TwincatPlcConnection`, `PlcSubscriptions` | `Start`, `Stop` | none | `App.xaml` |
| `TwincatHomingService` | `TwincatPlcConnection`, `PlcSubscriptions` | `Start`, `StartHoming`, `EndHoming` | `IsAvailable`, `UnavailableReason`, `ReportsHomed`, `IsHomed`, `IsHoming` | `App.xaml`, `AudioSettingsViewModel`, `AudioShellViewModel`, `IHomingService`, `MainWindowViewModel`, `ManualTabViewModel` and 1 more |
| `TwincatMachineModeLink` | `TwincatPlcConnection`, `PlcSubscriptions`, `RunModeSymbols`, `BypassSymbols`, `ICollection` | `Start`, `CanSelect`, `WhyNotSelectable`, `CanSet`, `CanHoldOut`, `Read`, `ApplyAsync` | none | `App.xaml`, `DeviceSettingsViewModel`, `IMachineModeLink`, `SettingsViewModel` |
| `TwincatMachineOrchestrator` | `TwincatPlcConnection`, `PlcSubscriptions`, `IDialogService`, `IHomingService`, `CommandSymbols` | `Start`, `StartAutoAsync`, `Pause`, `Resume`, `Stop`, `StartHomingAsync`, `ResetAlarms`, `SetManualMode`, `ReleaseManualModeOnExit` | `CurrentStatus`, `IsHomingDone`, `IsAutoRunning` | `App.xaml`, `AudioHomeViewModel`, `AudioSettingsViewModel`, `AudioShellViewModel`, `CNCRecipeViewModel`, `CalibrationViewModel` and 12 more |
| `ThirdPartyDeviceSymbols` | nothing | `NamedSymbols` | `Dispenser`, `Weighing`, `Vibration`, `Chiller`, `Laser` | `DeviceBlockSymbols`, `PlcSymbolMap`, `TwincatPlcDeviceService` |
| `PlcSymbolCheck` | `TwincatPlcConnection`, `PlcSubscriptions`, `PlcSymbolMap` | `Start`, `Summary` | `Missing`, `HasRun` | `App.xaml`, `PlcSymbolMap` |
| `CncAxisBlockSymbols` | nothing | `CommandMembers` | `Command`, `Status`, `AlarmActive`, `Enable`, `Disable`, `ClearError`, `Stop`, `JogForward`, `JogBackward`, `JogVelocity`, `JogMode`, `JogIncrement` and 6 more | `PlcSymbolMap`, `TwincatCncChannelService` |
| `CncMemberSymbols` | nothing | none | `JogModeRequest`, `Reset`, `MdiModeRequest`, `MdiProgram`, `CycleStart`, `CycleStop`, `AutoModeRequest`, `ProgramPath`, `ReferenceModeRequest`, `FeedOverride`, `MCodeAck`, `VeVariable` and 14 more | `PlcSymbolMap`, `TwincatCncChannelService` |
| `CncSymbols` | nothing | `RecipeColumnOf`, `AxisBlockPath`, `AxisCommandPath`, `ChannelMap` | `Channel`, `AxesPerChannel`, `Channels`, `PreInspectionRecipeGantry`, `PostInspectionRecipeGantry`, `Members`, `AxisIndex`, `RecipeColumn`, `GCodeAxis`, `TaughtVelocity`, `AxisCommand`, `AxisBlock` and 1 more | `PlcSymbolMap`, `TwincatCncAxisAdapter`, `TwincatCncChannelService`, `TwincatFiveAxisMotion`, `TwincatRecipeService` |
| `PlcSymbolMap` | nothing | `Load`, `NamedSymbols`, `Has`, `Of` | `Commands`, `Status`, `RunMode`, `Bypass`, `Alarms`, `SequenceLog`, `Sequences`, `CustomLog`, `Recipe`, `Calibration`, `Cnc`, `Process` and 7 more | `App.xaml`, `AuditResultWatcher`, `CameraNeedleCalibration`, `DeviceBlockSymbols`, `HiveUnitDataBuilder`, `NeedleModuleCalibration` and 15 more |
| `ProcessSymbols` | nothing | none | `GlueAlertLevel`, `GlueBuzzerMute`, `PictureDispensingStop`, `HmiStopRequest`, `UnitUploadNg`, `UnitUploadNgSerial`, `EarlyWarningLamp`, `EarlyWarningBuzzer`, `NgWarningBuzzer` | `PlcSymbolMap`, `UnitUploadNgSignal` |
| `GlueSymbols` | nothing | `NamedSymbols` | `Gantries`, `Weighing`, `Regressions`, `WeighingSettings`, `IsMapped` | `HiveUnitDataBuilder`, `PlcSymbolMap`, `RecordSymbols`, `TwincatDispenserDataService` |
| `GlueWeighingSymbols` | nothing | `Members` | `Count`, `Station`, `Path`, `Speed`, `WeightMg`, `NominalMg`, `LowerLimitMg`, `UpperLimitMg`, `IsManual`, `IsMapped` | `RecordSymbols`, `TwincatDispenserDataService` |
| `UnitRecordSymbols` | nothing | `All` | `Pass`, `CycleTime`, `Tossing`, `Iteration`, `Station`, `FailureCode`, `FixtureId`, `AoiStates`, `IsMapped` | `HiveUnitDataBuilder`, `PlcSymbolMap`, `PlcUnitDoneWatcher`, `RecordSymbols` |
| `TwincatRecipeService` | `TwincatPlcConnection`, `PlcSubscriptions`, `IRecipeService`, `CncSymbols` | `Start`, `WriteGantryRecipeAsync`, `WriteRobotRecipeAsync`, `WriteCncRecipeAsync`, `WriteCncInspectionRecipeAsync`, `WriteAllAsync`, `RowLabel`, `AxisLabel` | `IsAvailable`, `UnavailableReason` | `App.xaml`, `CNCRecipeViewModel`, `CncInspectionViewModels`, `GantryRecipeViewModel`, `IPlcRecipeService`, `JsonRecipeService` and 2 more |
| `AuditResultWatcher` | `TwincatPlcConnection`, `PlcSubscriptions`, `HiveService`, `HiveUnitDataBuilder`, `PlcSymbolMap` | `Start` | `RepeatabilityWired`, `PoseWired` | `App.xaml` |
| `HiveUnitDataBuilder` | `TwincatPlcConnection`, `PlcSymbolMap`, `HiveSettings`, `IMachineSettingsService`, `IConsumableStore`, `IDispenserDataService` | `SettingWarnings`, `Build`, `BuildDryRunUnit`, `BuildAudit`, `LimitsOf` | `UnavailableReason` | `App.xaml`, `AuditResultWatcher`, `DryRunLogToHive`, `PlcUnitDoneWatcher` |
| `PlcEventCounter` | `PlcSubscriptions`, `Action` | `Start` | `IsWired` | `AuditResultWatcher`, `PlcUnitDoneWatcher`, `TwincatDispenserDataService` |
| `PlcUnitDoneWatcher` | `TwincatPlcConnection`, `PlcSubscriptions`, `HiveService`, `PlcSymbolMap`, `IProductionRecorder`, `MachineRecordStore`, `HiveUnitDataBuilder`, `NgStatistics`, `Action`, `Func` | `Start` | `IsWired` | `App.xaml`, `AudioDataViewModel.Axis`, `ProductionLogRecorder` |
| `PlcPulse` | `TwincatPlcConnection` | none | `IsWired` | `App.xaml`, `UnitUploadNgSignal` |
| `WpfDialogService` | nothing | `ShowError`, `ShowWarning`, `ShowCaution`, `ShowInfo`, `Confirm` | none | `AccessControlTabViewModel`, `AeLimitsViewModel`, `App.xaml`, `AudioAlarmViewModel`, `AudioConfigViewModel`, `AudioDataViewModel` and 43 more |
| `TwincatCard` | `CardProperties` | `InstancePath`, `ConnectCard`, `DisconnectCard`, `Read`, `Write`, `WriteNoVerify`, `OnAllAxes`, `ReadDI`, `ReadDO`, `WriteDO`, `ReadAllInput`, `ReadAllOutput` | `InputArray`, `OutputArray`, `IOFirstIndex`, `ConnectionId`, `DBName`, `PortNo`, `Client`, `StepperDUTName`, `AxisStepperDUTName`, `ServoDUTName`, `CylinderDUTName`, `VacuumDUTName` and 10 more | `AxisServo`, `AxisStepper`, `CCDObjects`, `CardManager`, `Cylinder`, `CylinderObjects` and 18 more |
| `RobotIOLayout` | `Type` | `IsBool`, `Points`, `Value` | `Size`, `Name`, `Type` | `TwincatRobot` |
| `TwincatRobot` | `TwincatCard`, `RobotProperties` | `ReadAllInput`, `ReadAllOutput`, `WriteOutput` | `Id`, `Name`, `EnumName`, `StationName`, `InputSymbol`, `OutputSymbol`, `ConnectedSymbol`, `InputSize`, `OutputSize`, `InputPoints`, `OutputPoints`, `IsConnected` | `NetworkDeviceType`, `RobotHwIO`, `RobotObjects`, `TwincatDevices`, `TwincatRobotIOService` |

---

## 35. TwinCAT Variable Mapping Master Sheet

### 35.1 Every entry of `PlcSymbols.json`

- **PLC Variable** is the path of the entry in the file.
- A third-party device entry is relative to the device's block: `status.bready` of dispenser 1 is `MAIN.dispenser.dispenserdata[1].status.bready`.
- **Subscription:** *Watch* = for the whole run; *Follow* = while the screen is visible; *No* = written, or read on demand.
- Entries that are settings and not variables (pulse length, station numbers, axis order, mode numbers) are not listed; read them in the file.
- Data types are from the file's own type fields and comments. They were not compared with a PLC project.

| PLC Variable (map entry) | Data Type | PLC Location/Symbol | C# Mapping | Read/Write | UI Screen | UI Control | Subscription |
|---|---|---|---|---|---|---|---|
| `Alarms.List` | ARRAY[1..50] OF ST_Alarms | `GVL_Alarm.fbAlarmManager.aAlarms` | `AlarmSymbols` | Read | Alarm pop-up, Setting > Log, Home | Active alarm lists | Watch (own reader) |
| `Bypass.Devices.SafetyDoor[1]` | BOOL | `MAIN.safetycall.bFrontDoor_Bypass` | `BypassSymbols` | Read / Write | Config > Machine Configs > Device Settings | Bypass switches, station boxes | Yes |
| `Bypass.Devices.SafetyDoor[2]` | BOOL | `MAIN.safetycall.bBackDoor_Bypass` | `BypassSymbols` | Read / Write | Config > Machine Configs > Device Settings | Bypass switches, station boxes | Yes |
| `Bypass.MaintenanceStations.1` | BOOL | `BypassVariables.Maintenance_Station_1` | `BypassSymbols` | Read / Write | Config > Machine Configs > Device Settings | Bypass switches, station boxes | Yes |
| `Bypass.MaintenanceStations.2` | BOOL | `BypassVariables.Maintenance_Station_2` | `BypassSymbols` | Read / Write | Config > Machine Configs > Device Settings | Bypass switches, station boxes | Yes |
| `Calibration.Pose.DoneCount` | see comment | *blank: not in the PLC yet* | `RepeatabilitySymbols / PoseCalibrationSymbols` | Read | none | PD-13 / PD-14 audits | Watch when mapped |
| `Calibration.Repeatability.CaptureCount` | see comment | *blank: not in the PLC yet* | `RepeatabilitySymbols / PoseCalibrationSymbols` | Read | none | PD-13 / PD-14 audits | Watch when mapped |
| `Calibration.Repeatability.Serial` | STRING | *blank: not in the PLC yet* | `RepeatabilitySymbols / PoseCalibrationSymbols` | Read | none | PD-13 / PD-14 audits | Watch when mapped |
| `Calibration.Repeatability.Station` | INT | *blank: not in the PLC yet* | `RepeatabilitySymbols / PoseCalibrationSymbols` | Read | none | PD-13 / PD-14 audits | Watch when mapped |
| `Calibration.Repeatability.X` | LREAL | *blank: not in the PLC yet* | `RepeatabilitySymbols / PoseCalibrationSymbols` | Read | none | PD-13 / PD-14 audits | Watch when mapped |
| `Calibration.Repeatability.Y` | LREAL | *blank: not in the PLC yet* | `RepeatabilitySymbols / PoseCalibrationSymbols` | Read | none | PD-13 / PD-14 audits | Watch when mapped |
| `Calibration.Teach.CameraNeedle` | ARRAY OF ST_Teach... | `GVL_CalTeach.aCameraNeedle` | `CalibrationTeachSymbols` | Write | Config > Calibration | Save | No |
| `Calibration.Teach.FiveAxis` | ARRAY OF ST_Teach... | *blank: not in the PLC yet* | `CalibrationTeachSymbols` | Write | Config > Calibration | Save | No |
| `Calibration.Teach.NeedleModule` | ARRAY OF ST_Teach... | `GVL_CalTeach.aNeedleModule` | `CalibrationTeachSymbols` | Write | Config > Calibration | Save | No |
| `Calibration.Teach.Save` | BOOL | `GVL_CalTeach.bSave` | `CalibrationTeachSymbols` | Write | Config > Calibration | Save | No |
| `Calibration.Teach.SaveBusy` | BOOL (SaveErrorId: UDINT) | `GVL_CalTeach.bSaveBusy` | `CalibrationTeachSymbols` | Read | Config > Calibration | Save result | No (read while saving) |
| `Calibration.Teach.SaveDone` | BOOL (SaveErrorId: UDINT) | `GVL_CalTeach.bSaveDone` | `CalibrationTeachSymbols` | Read | Config > Calibration | Save result | No (read while saving) |
| `Calibration.Teach.SaveError` | BOOL (SaveErrorId: UDINT) | `GVL_CalTeach.bSaveError` | `CalibrationTeachSymbols` | Read | Config > Calibration | Save result | No (read while saving) |
| `Calibration.Teach.SaveErrorId` | BOOL (SaveErrorId: UDINT) | `GVL_CalTeach.nSaveErrId` | `CalibrationTeachSymbols` | Read | Config > Calibration | Save result | No (read while saving) |
| `Cnc.AxisBlock.AlarmActive` | CNC_HMI struct / BOOL | `MAIN.cnccall.cncItf[{n}].ALARM.bALARM_ACTIVE` | `CncAxisBlockSymbols` | Read | Setting > CNC | Axis chips | Follow |
| `Cnc.AxisBlock.ClearError` | member of HMI_CMD | `bCLEAR_ERROR` | `CncAxisBlockSymbols` | Write | Setting > CNC | Enable, Jog, Move, Stop, Clear Error | No |
| `Cnc.AxisBlock.Command` | member of HMI_CMD | `MAIN.cnccall.cncItf[{n}].HMI_CMD` | `CncAxisBlockSymbols` | Write | Setting > CNC | Enable, Jog, Move, Stop, Clear Error | No |
| `Cnc.AxisBlock.Disable` | member of HMI_CMD | `bAXIS_DISABLE` | `CncAxisBlockSymbols` | Write | Setting > CNC | Enable, Jog, Move, Stop, Clear Error | No |
| `Cnc.AxisBlock.Enable` | member of HMI_CMD | `bAXIS_ENABLE` | `CncAxisBlockSymbols` | Write | Setting > CNC | Enable, Jog, Move, Stop, Clear Error | No |
| `Cnc.AxisBlock.JogBackward` | member of HMI_CMD | `uJOG_CMD.bSERVO_JOB_BAC` | `CncAxisBlockSymbols` | Write | Setting > CNC | Enable, Jog, Move, Stop, Clear Error | No |
| `Cnc.AxisBlock.JogForward` | member of HMI_CMD | `uJOG_CMD.bSERVO_JOG_FOR` | `CncAxisBlockSymbols` | Write | Setting > CNC | Enable, Jog, Move, Stop, Clear Error | No |
| `Cnc.AxisBlock.JogIncrement` | member of HMI_CMD | `rJOG_INC` | `CncAxisBlockSymbols` | Write | Setting > CNC | Enable, Jog, Move, Stop, Clear Error | No |
| `Cnc.AxisBlock.JogMode` | member of HMI_CMD | `nJOG_MODE` | `CncAxisBlockSymbols` | Write | Setting > CNC | Enable, Jog, Move, Stop, Clear Error | No |
| `Cnc.AxisBlock.JogVelocity` | member of HMI_CMD | `uJOG_CMD.rJOG_VELOCITY` | `CncAxisBlockSymbols` | Write | Setting > CNC | Enable, Jog, Move, Stop, Clear Error | No |
| `Cnc.AxisBlock.MoveAcceleration` | member of HMI_CMD | `uABS_CMD.rAcc` | `CncAxisBlockSymbols` | Write | Setting > CNC | Enable, Jog, Move, Stop, Clear Error | No |
| `Cnc.AxisBlock.MoveDeceleration` | member of HMI_CMD | `uABS_CMD.rDec` | `CncAxisBlockSymbols` | Write | Setting > CNC | Enable, Jog, Move, Stop, Clear Error | No |
| `Cnc.AxisBlock.MoveExecute` | member of HMI_CMD | `uABS_CMD.bABS_MOVE_CMD` | `CncAxisBlockSymbols` | Write | Setting > CNC | Enable, Jog, Move, Stop, Clear Error | No |
| `Cnc.AxisBlock.MovePosition` | member of HMI_CMD | `uABS_CMD.rABS_POSITION` | `CncAxisBlockSymbols` | Write | Setting > CNC | Enable, Jog, Move, Stop, Clear Error | No |
| `Cnc.AxisBlock.MoveVelocity` | member of HMI_CMD | `uABS_CMD.rABS_VELOCITY` | `CncAxisBlockSymbols` | Write | Setting > CNC | Enable, Jog, Move, Stop, Clear Error | No |
| `Cnc.AxisBlock.Status` | CNC_HMI struct / BOOL | `MAIN.cnccall.cnc[{n}].HMI_DISPLAY` | `CncAxisBlockSymbols` | Read | Setting > CNC | Axis chips | Follow |
| `Cnc.AxisBlock.Stop` | member of HMI_CMD | `uHOME_CMD.bSTOP` | `CncAxisBlockSymbols` | Write | Setting > CNC | Enable, Jog, Move, Stop, Clear Error | No |
| `Cnc.AxisCommand.Acceleration` | member of stAbsCmd | `rAccelration` | `CncAxisCommandSymbols` | Write | Setting > CNC | Move | No |
| `Cnc.AxisCommand.Deceleration` | member of stAbsCmd | `rDeAccelration` | `CncAxisCommandSymbols` | Write | Setting > CNC | Move | No |
| `Cnc.AxisCommand.Execute` | member of stAbsCmd | `bExecute` | `CncAxisCommandSymbols` | Write | Setting > CNC | Move | No |
| `Cnc.AxisCommand.Jerk` | member of stAbsCmd | `rJerk` | `CncAxisCommandSymbols` | Write | Setting > CNC | Move | No |
| `Cnc.AxisCommand.Position` | member of stAbsCmd | `rPosition` | `CncAxisCommandSymbols` | Write | Setting > CNC | Move | No |
| `Cnc.AxisCommand.Velocity` | member of stAbsCmd | `rVelocity` | `CncAxisCommandSymbols` | Write | Setting > CNC | Move | No |
| `Cnc.Channel` | ST_PLC_To_UI and command struct | `GVL_Channel_Interface.CNCData.CNC_Ch[{channel}]` | `CncSymbols` | Read / Write | Setting > CNC | all | Follow |
| `Cnc.Members.AutoModeActive` | BOOL / LREAL | `PlcToUi.bAutoModeEnabled` | `CncMemberSymbols` | Read | Setting > CNC | Status chips, live values | Follow (inside PlcToUi) |
| `Cnc.Members.AutoModeRequest` | BOOL, STRING or number | `UiToPlc.bAutoMode` | `CncMemberSymbols` | Write | Setting > CNC | Mode, program, override, M-codes, VE | No |
| `Cnc.Members.AxisAbsCommand` | BOOL, STRING or number | `UiToPlc.stAxisCmd[{axis}].stAbsCmd` | `CncMemberSymbols` | Write | Setting > CNC | Mode, program, override, M-codes, VE | No |
| `Cnc.Members.AxisActualPosition` | BOOL / LREAL | `PlcToUi.stAxisCmdStatus[{axis}].rActPosACS` | `CncMemberSymbols` | Read | Setting > CNC | Status chips, live values | Follow (inside PlcToUi) |
| `Cnc.Members.AxisClearReference` | BOOL, STRING or number | `UiToPlc.stAxisCmd[{axis}].bClearReference` | `CncMemberSymbols` | Write | Setting > CNC | Mode, program, override, M-codes, VE | No |
| `Cnc.Members.AxisEnabled` | BOOL / LREAL | `PlcToUi.stAxisCmdStatus[{axis}].bEnabled` | `CncMemberSymbols` | Read | Setting > CNC | Status chips, live values | Follow (inside PlcToUi) |
| `Cnc.Members.AxisError` | BOOL / LREAL | `PlcToUi.stAxisCmdStatus[{axis}].bError` | `CncMemberSymbols` | Read | Setting > CNC | Status chips, live values | Follow (inside PlcToUi) |
| `Cnc.Members.AxisHomed` | BOOL / LREAL | `PlcToUi.stAxisCmdStatus[{axis}].bHomingDone` | `CncMemberSymbols` | Read | Setting > CNC | Status chips, live values | Follow (inside PlcToUi) |
| `Cnc.Members.AxisMoving` | BOOL / LREAL | `PlcToUi.stAxisCmdStatus[{axis}].bMoving` | `CncMemberSymbols` | Read | Setting > CNC | Status chips, live values | Follow (inside PlcToUi) |
| `Cnc.Members.AxisSetReference` | BOOL, STRING or number | `UiToPlc.stAxisCmd[{axis}].bSetReference` | `CncMemberSymbols` | Write | Setting > CNC | Mode, program, override, M-codes, VE | No |
| `Cnc.Members.CycleRunning` | BOOL / LREAL | `PlcToUi.bCycleRunning` | `CncMemberSymbols` | Read | Setting > CNC | Status chips, live values | Follow (inside PlcToUi) |
| `Cnc.Members.CycleStart` | BOOL, STRING or number | `UiToPlc.bCycleStart` | `CncMemberSymbols` | Write | Setting > CNC | Mode, program, override, M-codes, VE | No |
| `Cnc.Members.CycleStop` | BOOL, STRING or number | `UiToPlc.bCycleStop` | `CncMemberSymbols` | Write | Setting > CNC | Mode, program, override, M-codes, VE | No |
| `Cnc.Members.ErrorState` | BOOL / LREAL | `PlcToUi.bErrorState` | `CncMemberSymbols` | Read | Setting > CNC | Status chips, live values | Follow (inside PlcToUi) |
| `Cnc.Members.FeedOverride` | BOOL, STRING or number | `UiToPlc.nFeedOverride` | `CncMemberSymbols` | Write | Setting > CNC | Mode, program, override, M-codes, VE | No |
| `Cnc.Members.JogModeActive` | BOOL / LREAL | `PlcToUi.bJogModeEnabled` | `CncMemberSymbols` | Read | Setting > CNC | Status chips, live values | Follow (inside PlcToUi) |
| `Cnc.Members.JogModeRequest` | BOOL, STRING or number | `UiToPlc.bJogMode` | `CncMemberSymbols` | Write | Setting > CNC | Mode, program, override, M-codes, VE | No |
| `Cnc.Members.MCodeAck` | BOOL, STRING or number | `UiToPlc.MCodeAck[{index}]` | `CncMemberSymbols` | Write | Setting > CNC | Mode, program, override, M-codes, VE | No |
| `Cnc.Members.MdiModeActive` | BOOL / LREAL | `PlcToUi.bMDIModeEnabled` | `CncMemberSymbols` | Read | Setting > CNC | Status chips, live values | Follow (inside PlcToUi) |
| `Cnc.Members.MdiModeRequest` | BOOL, STRING or number | `UiToPlc.bMDIMode` | `CncMemberSymbols` | Write | Setting > CNC | Mode, program, override, M-codes, VE | No |
| `Cnc.Members.MdiProgram` | BOOL, STRING or number | `UiToPlc.sMDIProgram` | `CncMemberSymbols` | Write | Setting > CNC | Mode, program, override, M-codes, VE | No |
| `Cnc.Members.ProgramPath` | BOOL, STRING or number | `UiToPlc.sProgramPath` | `CncMemberSymbols` | Write | Setting > CNC | Mode, program, override, M-codes, VE | No |
| `Cnc.Members.ReferenceModeRequest` | BOOL, STRING or number | `UiToPlc.bReferenceMode` | `CncMemberSymbols` | Write | Setting > CNC | Mode, program, override, M-codes, VE | No |
| `Cnc.Members.Reset` | BOOL, STRING or number | `UiToPlc.bReset` | `CncMemberSymbols` | Write | Setting > CNC | Mode, program, override, M-codes, VE | No |
| `Cnc.Members.Status` | ST_PLC_To_UI and command struct | `PlcToUi` | `CncSymbols` | Read / Write | Setting > CNC | all | Follow |
| `Cnc.Members.VeVariable` | BOOL, STRING or number | `UiToPlc.stVEVar[{index}]` | `CncMemberSymbols` | Write | Setting > CNC | Mode, program, override, M-codes, VE | No |
| `Commands.HomingStart` | BOOL | *blank: not in the PLC yet* | `CommandSymbols` | Write | Setting > Log | Homing button | No |
| `Commands.ManualMode` | BOOL | `MAIN.modecall.bManualSelect` | `CommandSymbols` | Write (level) | Setting > Manual, CNC; Config > Calibration, Recipe > Gantry | none: held while the tab is open | No |
| `Commands.Pause` | BOOL | `MAIN.bPausePb` | `CommandSymbols` | Write (pulse 200 ms) | Indicator bar, every page | Start / Pause / Stop buttons | No |
| `Commands.Reset[1]` | BOOL | `MAIN.bResetPb` | `CommandSymbols` | Write (pulse) | Setting > Log | Reset button | No |
| `Commands.Start` | BOOL | `MAIN.bStartPb` | `CommandSymbols` | Write (pulse 200 ms) | Indicator bar, every page | Start / Pause / Stop buttons | No |
| `Commands.Stop` | BOOL | `MAIN.bStopPb` | `CommandSymbols` | Write (pulse 200 ms) | Indicator bar, every page | Start / Pause / Stop buttons | No |
| `CustomLog.Logs.DryRun` | FB_CustomLog | `MAIN.customlog.Logger[4]` | `CustomLogSymbols` | Read, ack written | Data; CSV files | Unit rows | Watch (write count) |
| `CustomLog.Logs.Production` | FB_CustomLog | `MAIN.customlog.Logger[1]` | `CustomLogSymbols` | Read, ack written | Data; CSV files | Unit rows | Watch (write count) |
| `CustomLog.Logs.StaticDynamic` | FB_CustomLog | `MAIN.customlog.Logger[5]` | `CustomLogSymbols` | Read, ack written | Data; CSV files | Unit rows | Watch (write count) |
| `Devices.IoStepper.Disable` | BOOL | `hmicmd.bdisable` | `IoStepperSymbols` | Write (level) | Setting > Manual > IO Stepper | Enable switch | No |
| `Devices.IoStepper.Enable` | BOOL | `hmicmd.benable` | `IoStepperSymbols` | Write (level) | Setting > Manual > IO Stepper | Enable switch | No |
| `Glue.Gantries.Front.LongPurgeCycles` | see the comment in the map | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Glue.Gantries.Front.NozzleHoursLeft` | see the comment in the map | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Glue.Gantries.Front.ProducedQty` | see the comment in the map | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Glue.Gantries.Front.RemainingPotLifeHours` | see the comment in the map | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Glue.Gantries.Front.ShortPurgeCycles` | see the comment in the map | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Glue.Gantries.Front.WeighingCycles` | see the comment in the map | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Glue.Gantries.Rear.LongPurgeCycles` | see the comment in the map | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Glue.Gantries.Rear.NozzleHoursLeft` | see the comment in the map | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Glue.Gantries.Rear.ProducedQty` | see the comment in the map | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Glue.Gantries.Rear.RemainingPotLifeHours` | see the comment in the map | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Glue.Gantries.Rear.ShortPurgeCycles` | see the comment in the map | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Glue.Gantries.Rear.WeighingCycles` | see the comment in the map | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Glue.Regressions[1].B` | see the comment in the map | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Glue.Regressions[1].R2` | see the comment in the map | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Glue.Regressions[1].W` | see the comment in the map | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Glue.Regressions[2].B` | see the comment in the map | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Glue.Regressions[2].R2` | see the comment in the map | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Glue.Regressions[2].W` | see the comment in the map | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Glue.Weighing.Count` | see the comment in the map | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Glue.Weighing.IsManual` | BOOL | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Glue.Weighing.LowerLimitMg` | REAL | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Glue.Weighing.NominalMg` | REAL | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Glue.Weighing.Path` | INT | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Glue.Weighing.Speed` | REAL | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Glue.Weighing.Station` | INT | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Glue.Weighing.UpperLimitMg` | REAL | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Glue.Weighing.WeightMg` | REAL | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Glue.WeighingSettings.AtShiftEnd` | see the comment in the map | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Glue.WeighingSettings.AtShiftStart` | see the comment in the map | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Glue.WeighingSettings.ByTime` | see the comment in the map | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Glue.WeighingSettings.ByUnitCount` | see the comment in the map | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Glue.WeighingSettings.IntervalMinutes` | see the comment in the map | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Glue.WeighingSettings.IntervalUnits` | see the comment in the map | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Glue.WeighingSettings.ShotsPerWeighing` | see the comment in the map | *blank: not in the PLC yet* | `GlueSymbols` | Read; settings also written | Data > Glue, Health | Glue and nozzle cards | No |
| `Process.EarlyWarningBuzzer` | BOOL | *blank: not in the PLC yet* | `ProcessSymbols` | Write | none | signals raised by HIVE, glue and picture checks | No |
| `Process.EarlyWarningLamp` | BOOL | *blank: not in the PLC yet* | `ProcessSymbols` | Write | none | signals raised by HIVE, glue and picture checks | No |
| `Process.GlueAlertLevel` | INT | *blank: not in the PLC yet* | `ProcessSymbols` | Write | none | glue warning level | No |
| `Process.GlueBuzzerMute` | BOOL | *blank: not in the PLC yet* | `ProcessSymbols` | Write | none | signals raised by HIVE, glue and picture checks | No |
| `Process.HmiStopRequest` | BOOL | *blank: not in the PLC yet* | `ProcessSymbols` | Write | none | signals raised by HIVE, glue and picture checks | No |
| `Process.NgWarningBuzzer` | BOOL | *blank: not in the PLC yet* | `ProcessSymbols` | Write | none | signals raised by HIVE, glue and picture checks | No |
| `Process.PictureDispensingStop` | BOOL | *blank: not in the PLC yet* | `ProcessSymbols` | Write | none | signals raised by HIVE, glue and picture checks | No |
| `Process.UnitUploadNg` | BOOL | *blank: not in the PLC yet* | `ProcessSymbols` | Write | none | signals raised by HIVE, glue and picture checks | No |
| `Process.UnitUploadNgSerial` | STRING | *blank: not in the PLC yet* | `ProcessSymbols` | Write | none | serial number of the NG unit | No |
| `Recipe.Gantry` | ARRAY OF FB_Recipe | `MAIN.recipe.Recipe` | `RecipeSymbols` | Write, read back | Config > Recipe; Setting > CNC | Save | No |
| `Recipe.Robot` | ARRAY OF typeRobotFB | *blank: not in the PLC yet* | `RecipeSymbols` | Write, read back | Config > Recipe > Robot | Save | No |
| `RunMode.Active` | INT (E_RunMode) | `MAIN.runmode.eMode` | `RunModeSymbols` | Read | Config > Machine Configs > Device Settings | Mode state | Yes |
| `RunMode.ChangeAllowed` | BOOL | `MAIN.runmode.bChangeAllowed` | `RunModeSymbols` | Read | Config > Machine Configs > Device Settings | Save enable | Yes |
| `RunMode.Request` | INT (E_RunMode) | `MAIN.runmode.eRequest` | `RunModeSymbols` | Write | Config > Machine Configs > Device Settings | Mode buttons, Save | No |
| `SequenceLog.Entries[1]` | ST_SeqLog | `MAIN.seqlog.aLog[1]` | `SequenceLogSymbols` | Read | Setting > Log | Running log | Watch, 10 ms |
| `SequenceLog.Entries[2]` | ST_SeqLog | `MAIN.seqlog.aLog[2]` | `SequenceLogSymbols` | Read | Setting > Log | Running log | Watch, 10 ms |
| `SequenceLog.Entries[3]` | ST_SeqLog | `MAIN.seqlog.aLog[3]` | `SequenceLogSymbols` | Read | Setting > Log | Running log | Watch, 10 ms |
| `SequenceLog.Entries[4]` | ST_SeqLog | `MAIN.seqlog.aLog[4]` | `SequenceLogSymbols` | Read | Setting > Log | Running log | Watch, 10 ms |
| `SequenceLog.Entries[5]` | ST_SeqLog | `MAIN.seqlog.aLog[5]` | `SequenceLogSymbols` | Read | Setting > Log | Running log | Watch, 10 ms |
| `SequenceLog.Entries[6]` | ST_SeqLog | `MAIN.seqlog.aLog[6]` | `SequenceLogSymbols` | Read | Setting > Log | Running log | Watch, 10 ms |
| `SequenceLog.Entries[7]` | ST_SeqLog | `MAIN.seqlog.aLog[7]` | `SequenceLogSymbols` | Read | Setting > Log | Running log | Watch, 10 ms |
| `SequenceLog.Entries[8]` | ST_SeqLog | `MAIN.seqlog.aLog[8]` | `SequenceLogSymbols` | Read | Setting > Log | Running log | Watch, 10 ms |
| `SequenceLog.Entries[9]` | ST_SeqLog | `MAIN.seqlog.aLog[9]` | `SequenceLogSymbols` | Read | Setting > Log | Running log | Watch, 10 ms |
| `SequenceLog.Entries[10]` | ST_SeqLog | `MAIN.seqlog.aLog[10]` | `SequenceLogSymbols` | Read | Setting > Log | Running log | Watch, 10 ms |
| `Sequences.10.Disabled` | BOOL | *blank: not in the PLC yet* | `SequenceSymbols` | Read | none | HIVE sequence states | Watch when mapped |
| `Sequences.10.Workaround` | BOOL | *blank: not in the PLC yet* | `SequenceSymbols` | Read | none | HIVE sequence states | Watch when mapped |
| `Sequences.21.Disabled` | BOOL | `BypassVariables.Maintenance_Station_1` | `SequenceSymbols` | Read | none | HIVE sequence states | Watch when mapped |
| `Sequences.21.Workaround` | BOOL | *blank: not in the PLC yet* | `SequenceSymbols` | Read | none | HIVE sequence states | Watch when mapped |
| `Sequences.22.Disabled` | BOOL | `BypassVariables.Maintenance_Station_2` | `SequenceSymbols` | Read | none | HIVE sequence states | Watch when mapped |
| `Sequences.22.Workaround` | BOOL | *blank: not in the PLC yet* | `SequenceSymbols` | Read | none | HIVE sequence states | Watch when mapped |
| `Status.HomingDone` | BOOL | `MAIN.modecall.fbMode.bHomed` | `StatusSymbols` | Read | Setting > Log | Homing button | Watch |
| `Status.MachineState` | INT (E_MachineState) | `GVL_Module.eStationState` | `StatusSymbols` | Read | Every page | Start / Pause / Stop states, HIVE chip | Watch |
| `Status.OperatorMessage` | STRING | `MAIN.modecall.fbMode.sMessage` | `StatusSymbols` | Read | none directly | homing and state messages | No (read on demand) |
| `Status.UnitDoneCount` | see comment | *blank: not in the PLC yet* | `StatusSymbols` | Read | Data (unit rows) | Unit table | Watch when mapped |
| `Status.UnitDoneSerial` | see comment | *blank: not in the PLC yet* | `StatusSymbols` | Read | Data (unit rows) | Unit table | Watch when mapped |
| `Status.UnitEntered` | INT counter | `Scanning_Dry.i` | `StatusSymbols` | Read | none | HIVE running / idle rule | Watch |
| `ThirdPartyDevices.Chiller.Instances[1].Path` | block | `MAIN.chillercall.chiller_data[1]` | `ThirdPartyDeviceSymbols` | block path | Setting > Manual > Chiller | device selector | the block of the device |
| `ThirdPartyDevices.Chiller.Instances[2].Path` | block | `MAIN.chillercall.chiller_data[2]` | `ThirdPartyDeviceSymbols` | block path | Setting > Manual > Chiller | device selector | the block of the device |
| `ThirdPartyDevices.Chiller.Members.AlarmText` | STRING(120) | `status.salarmtext` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Chiller | `AlarmText` | Follow |
| `ThirdPartyDevices.Chiller.Members.CommError` | BOOL | `alarm.bcommerror` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Chiller | `CommError` | Follow |
| `ThirdPartyDevices.Chiller.Members.Connected` | BOOL | `status.bconnect` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Chiller | `Connected` | Follow |
| `ThirdPartyDevices.Chiller.Members.Error` | BOOL | `status.berror` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Chiller | `Error` | Follow |
| `ThirdPartyDevices.Chiller.Members.ErrorId` | UDINT | `status.nerrorid` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Chiller | `ErrorId` | Follow |
| `ThirdPartyDevices.Chiller.Members.InRange` | BOOL | `out.binrange` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Chiller | `InRange` | Follow |
| `ThirdPartyDevices.Chiller.Members.MaxTemperature` | REAL | `par.fmaxtemp` | `ThirdPartyDeviceSymbols` | Write, read back | Setting > Manual > Chiller | `MaxTemperature` | Follow |
| `ThirdPartyDevices.Chiller.Members.MinTemperature` | REAL | `par.fmintemp` | `ThirdPartyDeviceSymbols` | Write, read back | Setting > Manual > Chiller | `MinTemperature` | Follow |
| `ThirdPartyDevices.Chiller.Members.ModbusAddress` | USINT | `config.nmodbusaddress` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Chiller | `ModbusAddress` | Follow |
| `ThirdPartyDevices.Chiller.Members.NotReached` | BOOL | `alarm.bnotreached` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Chiller | `NotReached` | Follow |
| `ThirdPartyDevices.Chiller.Members.Off` | BOOL | `hmicmd.boff` | `ThirdPartyDeviceSymbols` | Write | Setting > Manual > Chiller | `Off` | No |
| `ThirdPartyDevices.Chiller.Members.On` | BOOL | `hmicmd.bon` | `ThirdPartyDeviceSymbols` | Write | Setting > Manual > Chiller | `On` | No |
| `ThirdPartyDevices.Chiller.Members.OutOfRange` | BOOL | `alarm.boutofrange` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Chiller | `OutOfRange` | Follow |
| `ThirdPartyDevices.Chiller.Members.ReachTime` | TIME | `par.treachtime` | `ThirdPartyDeviceSymbols` | Write, read back | Setting > Manual > Chiller | `ReachTime` | Follow |
| `ThirdPartyDevices.Chiller.Members.Ready` | BOOL | `status.bready` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Chiller | `Ready` | Follow |
| `ThirdPartyDevices.Chiller.Members.Reset` | BOOL | `hmicmd.breset` | `ThirdPartyDeviceSymbols` | Write | Setting > Manual > Chiller | `Reset` | No |
| `ThirdPartyDevices.Chiller.Members.Running` | BOOL | `status.brunning` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Chiller | `Running` | Follow |
| `ThirdPartyDevices.Chiller.Members.SensorCode` | UINT | `status.nsensorcode` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Chiller | `SensorCode` | Follow |
| `ThirdPartyDevices.Chiller.Members.SensorError` | BOOL | `alarm.bsensorerror` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Chiller | `SensorError` | Follow |
| `ThirdPartyDevices.Chiller.Members.SensorOk` | BOOL | `status.bsensorok` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Chiller | `SensorOk` | Follow |
| `ThirdPartyDevices.Chiller.Members.SetTemperature` | REAL | `status.Temp_setvalue` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Chiller | `SetTemperature` | Follow |
| `ThirdPartyDevices.Chiller.Members.StableTime` | TIME | `par.tstabletime` | `ThirdPartyDeviceSymbols` | Write, read back | Setting > Manual > Chiller | `StableTime` | Follow |
| `ThirdPartyDevices.Chiller.Members.TargetTemperature` | REAL | `par.fsettemp` | `ThirdPartyDeviceSymbols` | Write, read back | Setting > Manual > Chiller | `TargetTemperature` | Follow |
| `ThirdPartyDevices.Chiller.Members.Temperature` | REAL | `status.Temp_currentvalue` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Chiller | `Temperature` | Follow |
| `ThirdPartyDevices.Chiller.Members.TemperatureReached` | BOOL | `out.btempreached` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Chiller | `TemperatureReached` | Follow |
| `ThirdPartyDevices.Chiller.Members.Tolerance` | REAL | `par.ftolerance` | `ThirdPartyDeviceSymbols` | Write, read back | Setting > Manual > Chiller | `Tolerance` | Follow |
| `ThirdPartyDevices.Chiller.Members.WriteBusy` | BOOL | `status.bwritebusy` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Chiller | `WriteBusy` | Follow |
| `ThirdPartyDevices.Chiller.Members.WriteError` | BOOL | `alarm.bwriteerror` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Chiller | `WriteError` | Follow |
| `ThirdPartyDevices.Dispenser.Instances[1].Path` | block | `MAIN.dispenser.dispenserdata[1]` | `ThirdPartyDeviceSymbols` | block path | Setting > Manual > Dispenser | device selector | the block of the device |
| `ThirdPartyDevices.Dispenser.Instances[2].Path` | block | `MAIN.dispenser.dispenserdata[2]` | `ThirdPartyDeviceSymbols` | block path | Setting > Manual > Dispenser | device selector | the block of the device |
| `ThirdPartyDevices.Dispenser.Members.AlarmActive` | BOOL | `alarm.alarmActive` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `AlarmActive` | Follow |
| `ThirdPartyDevices.Dispenser.Members.AlarmCode` | UDINT | `alarm.errorid` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `AlarmCode` | Follow |
| `ThirdPartyDevices.Dispenser.Members.AlarmText` | STRING(100) | `alarm.errordescription` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `AlarmText` | Follow |
| `ThirdPartyDevices.Dispenser.Members.AutoMode` | BOOL | `in.automode` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `AutoMode` | Follow |
| `ThirdPartyDevices.Dispenser.Members.Busy` | BOOL | `status.bbusy` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `Busy` | Follow |
| `ThirdPartyDevices.Dispenser.Members.Connected` | BOOL | `status.bconnect` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `Connected` | Follow |
| `ThirdPartyDevices.Dispenser.Members.CurrentA` | REAL | `status.fCurrentA` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `CurrentA` | Follow |
| `ThirdPartyDevices.Dispenser.Members.CurrentB` | REAL | `status.fCurrentB` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `CurrentB` | Follow |
| `ThirdPartyDevices.Dispenser.Members.DataValid` | BOOL | `status.bdatavalid` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `DataValid` | Follow |
| `ThirdPartyDevices.Dispenser.Members.DeviceAlarm` | INT | `status.nAlarm` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `DeviceAlarm` | Follow |
| `ThirdPartyDevices.Dispenser.Members.Dispensing` | BOOL | `status.bdispensing` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `Dispensing` | Follow |
| `ThirdPartyDevices.Dispenser.Members.Done` | BOOL | `status.bdone` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `Done` | Follow |
| `ThirdPartyDevices.Dispenser.Members.DropInterval` | REAL | `status.fDropInterval` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `DropInterval` | Follow |
| `ThirdPartyDevices.Dispenser.Members.DropSpeed` | REAL | `status.fDropSpeed` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `DropSpeed` | Follow |
| `ThirdPartyDevices.Dispenser.Members.DropTime` | REAL | `status.fDropTime` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `DropTime` | Follow |
| `ThirdPartyDevices.Dispenser.Members.DualFluid` | BOOL | `config.bdualfluid` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `DualFluid` | Follow |
| `ThirdPartyDevices.Dispenser.Members.Error` | BOOL | `status.berror` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `Error` | Follow |
| `ThirdPartyDevices.Dispenser.Members.GlueA` | REAL | `status.fGlueA` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `GlueA` | Follow |
| `ThirdPartyDevices.Dispenser.Members.GlueB` | REAL | `status.fGlueB` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `GlueB` | Follow |
| `ThirdPartyDevices.Dispenser.Members.LastReply` | STRING(80) | `status.sreply` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `LastReply` | Follow |
| `ThirdPartyDevices.Dispenser.Members.LevelDeviation` | REAL | `status.fLevelDev` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `LevelDeviation` | Follow |
| `ThirdPartyDevices.Dispenser.Members.Mode` | INT | `status.nMode` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `Mode` | Follow |
| `ThirdPartyDevices.Dispenser.Members.OutputA` | REAL | `status.fOutputA` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `OutputA` | Follow |
| `ThirdPartyDevices.Dispenser.Members.OutputB` | REAL | `status.fOutputB` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `OutputB` | Follow |
| `ThirdPartyDevices.Dispenser.Members.PowerOn` | BOOL | `status.bpoweron` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `PowerOn` | Follow |
| `ThirdPartyDevices.Dispenser.Members.PressureA` | REAL | `status.fPressureA` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `PressureA` | Follow |
| `ThirdPartyDevices.Dispenser.Members.PressureB` | REAL | `status.fPressureB` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `PressureB` | Follow |
| `ThirdPartyDevices.Dispenser.Members.PressureLimit` | REAL | `status.fPressLimit` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `PressureLimit` | Follow |
| `ThirdPartyDevices.Dispenser.Members.Ratio` | UINT | `hmicmd.mixing_ratio` | `ThirdPartyDeviceSymbols` | Write | Setting > Manual > Dispenser | `Ratio` | No |
| `ThirdPartyDevices.Dispenser.Members.RatioFix` | REAL | `status.fRatioFix` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `RatioFix` | Follow |
| `ThirdPartyDevices.Dispenser.Members.RatioInUse` | REAL | `par.fratio` | `ThirdPartyDeviceSymbols` | Write, read back | Setting > Manual > Dispenser | `RatioInUse` | Follow |
| `ThirdPartyDevices.Dispenser.Members.ReadStatus` | BOOL | `hmicmd.breadstatus` | `ThirdPartyDeviceSymbols` | Write | Setting > Manual > Dispenser | `ReadStatus` | No |
| `ThirdPartyDevices.Dispenser.Members.Ready` | BOOL | `status.bready` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `Ready` | Follow |
| `ThirdPartyDevices.Dispenser.Members.Recipe` | UINT | `hmicmd.recipe` | `ThirdPartyDeviceSymbols` | Write | Setting > Manual > Dispenser | `Recipe` | No |
| `ThirdPartyDevices.Dispenser.Members.RecipeInUse` | UINT | `par.nrecipe` | `ThirdPartyDeviceSymbols` | Write, read back | Setting > Manual > Dispenser | `RecipeInUse` | Follow |
| `ThirdPartyDevices.Dispenser.Members.ReportedAutoSpeed` | REAL | `status.fAutoSpeed` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `ReportedAutoSpeed` | Follow |
| `ThirdPartyDevices.Dispenser.Members.ReportedRatio` | REAL | `status.fRatio` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `ReportedRatio` | Follow |
| `ThirdPartyDevices.Dispenser.Members.ReportedTime` | REAL | `status.fTime` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `ReportedTime` | Follow |
| `ThirdPartyDevices.Dispenser.Members.ReportedTimeSpeed` | REAL | `status.fTimeSpeed` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `ReportedTimeSpeed` | Follow |
| `ThirdPartyDevices.Dispenser.Members.ReportedVolume` | REAL | `status.fVolume` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `ReportedVolume` | Follow |
| `ThirdPartyDevices.Dispenser.Members.ReportedVolumeSpeed` | REAL | `status.fVolumeSpeed` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `ReportedVolumeSpeed` | Follow |
| `ThirdPartyDevices.Dispenser.Members.Reset` | BOOL | `hmicmd.breset` | `ThirdPartyDeviceSymbols` | Write | Setting > Manual > Dispenser | `Reset` | No |
| `ThirdPartyDevices.Dispenser.Members.Save` | BOOL | `hmicmd.bsave` | `ThirdPartyDeviceSymbols` | Write | Setting > Manual > Dispenser | `Save` | No |
| `ThirdPartyDevices.Dispenser.Members.Speed` | UINT | `hmicmd.auto_speed` | `ThirdPartyDeviceSymbols` | Write | Setting > Manual > Dispenser | `Speed` | No |
| `ThirdPartyDevices.Dispenser.Members.SpeedA` | REAL | `status.fSpeedA` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `SpeedA` | Follow |
| `ThirdPartyDevices.Dispenser.Members.SpeedB` | REAL | `status.fSpeedB` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `SpeedB` | Follow |
| `ThirdPartyDevices.Dispenser.Members.SpeedInUse` | REAL | `par.fspeed` | `ThirdPartyDeviceSymbols` | Write, read back | Setting > Manual > Dispenser | `SpeedInUse` | Follow |
| `ThirdPartyDevices.Dispenser.Members.Start` | BOOL | `hmicmd.bstart` | `ThirdPartyDeviceSymbols` | Write | Setting > Manual > Dispenser | `Start` | No |
| `ThirdPartyDevices.Dispenser.Members.Stop` | BOOL | `hmicmd.bstop` | `ThirdPartyDeviceSymbols` | Write | Setting > Manual > Dispenser | `Stop` | No |
| `ThirdPartyDevices.Dispenser.Members.SuctionOn` | BOOL | `status.bSuctionOn` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `SuctionOn` | Follow |
| `ThirdPartyDevices.Dispenser.Members.SuctionSpeed` | REAL | `status.fSuctionSpeed` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `SuctionSpeed` | Follow |
| `ThirdPartyDevices.Dispenser.Members.SuctionTime` | REAL | `status.fSuctionTime` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `SuctionTime` | Follow |
| `ThirdPartyDevices.Dispenser.Members.Time` | UINT | `hmicmd.time_mode` | `ThirdPartyDeviceSymbols` | Write | Setting > Manual > Dispenser | `Time` | No |
| `ThirdPartyDevices.Dispenser.Members.TimeInUse` | REAL | `par.ftime` | `ThirdPartyDeviceSymbols` | Write, read back | Setting > Manual > Dispenser | `TimeInUse` | Follow |
| `ThirdPartyDevices.Dispenser.Members.TurnsA` | REAL | `status.fTurnsA` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `TurnsA` | Follow |
| `ThirdPartyDevices.Dispenser.Members.TurnsB` | REAL | `status.fTurnsB` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Dispenser | `TurnsB` | Follow |
| `ThirdPartyDevices.Dispenser.Members.Volume` | UINT | `hmicmd.volume_mode` | `ThirdPartyDeviceSymbols` | Write | Setting > Manual > Dispenser | `Volume` | No |
| `ThirdPartyDevices.Dispenser.Members.VolumeInUse` | REAL | `par.fvolume` | `ThirdPartyDeviceSymbols` | Write, read back | Setting > Manual > Dispenser | `VolumeInUse` | Follow |
| `ThirdPartyDevices.Laser.Instances[1].Path` | block | `MAIN.lasercall.laser_data[1]` | `ThirdPartyDeviceSymbols` | block path | Setting > Manual > Laser | device selector | the block of the device |
| `ThirdPartyDevices.Laser.Instances[2].Path` | block | `MAIN.lasercall.laser_data[2]` | `ThirdPartyDeviceSymbols` | block path | Setting > Manual > Laser | device selector | the block of the device |
| `ThirdPartyDevices.Laser.Instances[3].Path` | block | `MAIN.lasercall.laser_data[3]` | `ThirdPartyDeviceSymbols` | block path | Setting > Manual > Laser | device selector | the block of the device |
| `ThirdPartyDevices.Laser.Instances[4].Path` | block | `MAIN.lasercall.laser_data[4]` | `ThirdPartyDeviceSymbols` | block path | Setting > Manual > Laser | device selector | the block of the device |
| `ThirdPartyDevices.Laser.Members.AlarmText` | STRING(120) | `status.salarmtext` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Laser | `AlarmText` | Follow |
| `ThirdPartyDevices.Laser.Members.AmplifierError` | BOOL | `alarm.bamperror` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Laser | `AmplifierError` | Follow |
| `ThirdPartyDevices.Laser.Members.AmplifierId` | USINT | `config.nid` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Laser | `AmplifierId` | Follow |
| `ThirdPartyDevices.Laser.Members.ClearZero` | BOOL | `hmicmd.bclearzero` | `ThirdPartyDeviceSymbols` | Write | Setting > Manual > Laser | `ClearZero` | No |
| `ThirdPartyDevices.Laser.Members.CommError` | BOOL | `alarm.bcommerror` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Laser | `CommError` | Follow |
| `ThirdPartyDevices.Laser.Members.Connected` | BOOL | `status.bconnect` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Laser | `Connected` | Follow |
| `ThirdPartyDevices.Laser.Members.Distance` | REAL | `status.fcurrentvalue` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Laser | `Distance` | Follow |
| `ThirdPartyDevices.Laser.Members.Error` | BOOL | `status.berror` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Laser | `Error` | Follow |
| `ThirdPartyDevices.Laser.Members.Fail` | BOOL | `status.bfail` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Laser | `Fail` | Follow |
| `ThirdPartyDevices.Laser.Members.Invalid` | BOOL | `alarm.binvalid` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Laser | `Invalid` | Follow |
| `ThirdPartyDevices.Laser.Members.LimitError` | BOOL | `alarm.blimiterror` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Laser | `LimitError` | Follow |
| `ThirdPartyDevices.Laser.Members.MaxLimit` | REAL | `par.fmaxlimit` | `ThirdPartyDeviceSymbols` | Write, read back | Setting > Manual > Laser | `MaxLimit` | Follow |
| `ThirdPartyDevices.Laser.Members.MinLimit` | REAL | `par.fminlimit` | `ThirdPartyDeviceSymbols` | Write, read back | Setting > Manual > Laser | `MinLimit` | Follow |
| `ThirdPartyDevices.Laser.Members.OverRange` | BOOL | `alarm.boverrange` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Laser | `OverRange` | Follow |
| `ThirdPartyDevices.Laser.Members.Pass` | BOOL | `status.bpass` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Laser | `Pass` | Follow |
| `ThirdPartyDevices.Laser.Members.RawDistance` | REAL | `status.fdistance` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Laser | `RawDistance` | Follow |
| `ThirdPartyDevices.Laser.Members.Ready` | BOOL | `out.bready` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Laser | `Ready` | Follow |
| `ThirdPartyDevices.Laser.Members.Scale` | REAL | `config.fscale` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Laser | `Scale` | Follow |
| `ThirdPartyDevices.Laser.Members.SystemError` | BOOL | `ecatcmd.bsyserror` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Laser | `SystemError` | Follow |
| `ThirdPartyDevices.Laser.Members.SystemErrorCode` | UINT | `ecatcmd.nsyserrorcode` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Laser | `SystemErrorCode` | Follow |
| `ThirdPartyDevices.Laser.Members.UnderRange` | BOOL | `alarm.bunderrange` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Laser | `UnderRange` | Follow |
| `ThirdPartyDevices.Laser.Members.Valid` | BOOL | `status.bvalid` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Laser | `Valid` | Follow |
| `ThirdPartyDevices.Laser.Members.Warning` | BOOL | `ecatcmd.bwarning` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Laser | `Warning` | Follow |
| `ThirdPartyDevices.Laser.Members.Zero` | BOOL | `hmicmd.bzero` | `ThirdPartyDeviceSymbols` | Write | Setting > Manual > Laser | `Zero` | No |
| `ThirdPartyDevices.Laser.Members.ZeroActive` | BOOL | `status.bzeroactive` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Laser | `ZeroActive` | Follow |
| `ThirdPartyDevices.Laser.Members.ZeroOffset` | REAL | `par.fzerooffset` | `ThirdPartyDeviceSymbols` | Write, read back | Setting > Manual > Laser | `ZeroOffset` | Follow |
| `ThirdPartyDevices.Vibration.Instances[1].Path` | block | `MAIN.vibrationcall.vibsen_data[1]` | `ThirdPartyDeviceSymbols` | block path | Setting > Manual > Vibration | device selector | the block of the device |
| `ThirdPartyDevices.Vibration.Instances[2].Path` | block | `MAIN.vibrationcall.vibsen_data[2]` | `ThirdPartyDeviceSymbols` | block path | Setting > Manual > Vibration | device selector | the block of the device |
| `ThirdPartyDevices.Vibration.Instances[3].Path` | block | `MAIN.vibrationcall.vibsen_data[3]` | `ThirdPartyDeviceSymbols` | block path | Setting > Manual > Vibration | device selector | the block of the device |
| `ThirdPartyDevices.Vibration.Instances[4].Path` | block | `MAIN.vibrationcall.vibsen_data[4]` | `ThirdPartyDeviceSymbols` | block path | Setting > Manual > Vibration | device selector | the block of the device |
| `ThirdPartyDevices.Vibration.Members.AlarmActive` | BOOL | `alarm.berror` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Vibration | `AlarmActive` | Follow |
| `ThirdPartyDevices.Vibration.Members.AlarmCode` | UDINT | `alarm.nerrorid` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Vibration | `AlarmCode` | Follow |
| `ThirdPartyDevices.Vibration.Members.Axis` | UINT | `config.naxisselection` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Vibration | `Axis` | Follow |
| `ThirdPartyDevices.Vibration.Members.BaudRate` | UINT | `status.baudrate` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Vibration | `BaudRate` | Follow |
| `ThirdPartyDevices.Vibration.Members.BaudRateText` | STRING(50) | `status.Sbaudrate` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Vibration | `BaudRateText` | Follow |
| `ThirdPartyDevices.Vibration.Members.Busy` | BOOL | `status.bbusy` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Vibration | `Busy` | Follow |
| `ThirdPartyDevices.Vibration.Members.CommError` | BOOL | `status.berror` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Vibration | `CommError` | Follow |
| `ThirdPartyDevices.Vibration.Members.ConfigReadDone` | BOOL | `status.bcfgreaddone` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Vibration | `ConfigReadDone` | Follow |
| `ThirdPartyDevices.Vibration.Members.ConfigWriteDone` | BOOL | `status.bwritedone` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Vibration | `ConfigWriteDone` | Follow |
| `ThirdPartyDevices.Vibration.Members.ConfigWriteError` | BOOL | `status.bwriteerror` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Vibration | `ConfigWriteError` | Follow |
| `ThirdPartyDevices.Vibration.Members.Connected` | BOOL | `status.bconnect` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Vibration | `Connected` | Follow |
| `ThirdPartyDevices.Vibration.Members.DataValid` | BOOL | `status.bdatavalid` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Vibration | `DataValid` | Follow |
| `ThirdPartyDevices.Vibration.Members.DeviceName` | STRING(50) | `config.sdevicename` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Vibration | `DeviceName` | Follow |
| `ThirdPartyDevices.Vibration.Members.ErrorId` | UDINT | `status.nerrorid` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Vibration | `ErrorId` | Follow |
| `ThirdPartyDevices.Vibration.Members.ErrorText` | STRING(100) | `alarm.errordescription` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Vibration | `ErrorText` | Follow |
| `ThirdPartyDevices.Vibration.Members.Fmax` | USINT | `config.nfmaxsetting` | `ThirdPartyDeviceSymbols` | Write | Setting > Manual > Vibration | `Fmax` | No |
| `ThirdPartyDevices.Vibration.Members.FmaxInUse` | UINT | `status.readfmax` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Vibration | `FmaxInUse` | Follow |
| `ThirdPartyDevices.Vibration.Members.ModbusAddress` | UINT | `status.modbusaddress` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Vibration | `ModbusAddress` | Follow |
| `ThirdPartyDevices.Vibration.Members.Monitoring` | BOOL | `hmicmd.breaddata` | `ThirdPartyDeviceSymbols` | Write | Setting > Manual > Vibration | `Monitoring` | No |
| `ThirdPartyDevices.Vibration.Members.OverJerk` | BOOL | `status.boverjerk` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Vibration | `OverJerk` | Follow |
| `ThirdPartyDevices.Vibration.Members.OverJerkLimit` | REAL | `par.foverjerklimit` | `ThirdPartyDeviceSymbols` | Write, read back | Setting > Manual > Vibration | `OverJerkLimit` | Follow |
| `ThirdPartyDevices.Vibration.Members.OverTemperature` | BOOL | `status.bovertemp` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Vibration | `OverTemperature` | Follow |
| `ThirdPartyDevices.Vibration.Members.OverTemperatureLimit` | REAL | `par.fovertemplimit` | `ThirdPartyDeviceSymbols` | Write, read back | Setting > Manual > Vibration | `OverTemperatureLimit` | Follow |
| `ThirdPartyDevices.Vibration.Members.Parity` | UINT | `status.parity` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Vibration | `Parity` | Follow |
| `ThirdPartyDevices.Vibration.Members.ParityText` | STRING(50) | `status.Sparity` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Vibration | `ParityText` | Follow |
| `ThirdPartyDevices.Vibration.Members.ReadSettings` | BOOL | `hmicmd.breadconfig` | `ThirdPartyDeviceSymbols` | Write | Setting > Manual > Vibration | `ReadSettings` | No |
| `ThirdPartyDevices.Vibration.Members.Reset` | BOOL | `hmicmd.breset` | `ThirdPartyDeviceSymbols` | Write | Setting > Manual > Vibration | `Reset` | No |
| `ThirdPartyDevices.Vibration.Members.ScaleFactor` | REAL | `par.fscale` | `ThirdPartyDeviceSymbols` | Write, read back | Setting > Manual > Vibration | `ScaleFactor` | Follow |
| `ThirdPartyDevices.Vibration.Members.StationName` | STRING(80) | `config.sstationname` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Vibration | `StationName` | Follow |
| `ThirdPartyDevices.Vibration.Members.Temperature` | REAL | `status.Temp_currentvalue` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Vibration | `Temperature` | Follow |
| `ThirdPartyDevices.Vibration.Members.TemperatureMax` | REAL | `par.ftempmaxlimit` | `ThirdPartyDeviceSymbols` | Write, read back | Setting > Manual > Vibration | `TemperatureMax` | Follow |
| `ThirdPartyDevices.Vibration.Members.TemperatureMin` | REAL | `par.ftempminlimit` | `ThirdPartyDeviceSymbols` | Write, read back | Setting > Manual > Vibration | `TemperatureMin` | Follow |
| `ThirdPartyDevices.Vibration.Members.TemperatureWarning` | BOOL | `status.bwarning_temp` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Vibration | `TemperatureWarning` | Follow |
| `ThirdPartyDevices.Vibration.Members.Vibration` | REAL | `status.Vib_currentvalue` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Vibration | `Vibration` | Follow |
| `ThirdPartyDevices.Vibration.Members.VibrationMax` | REAL | `par.fmaxlimit` | `ThirdPartyDeviceSymbols` | Write, read back | Setting > Manual > Vibration | `VibrationMax` | Follow |
| `ThirdPartyDevices.Vibration.Members.VibrationMin` | REAL | `par.fminlimit` | `ThirdPartyDeviceSymbols` | Write, read back | Setting > Manual > Vibration | `VibrationMin` | Follow |
| `ThirdPartyDevices.Vibration.Members.VibrationWarning` | BOOL | `status.bwarning_vib` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Vibration | `VibrationWarning` | Follow |
| `ThirdPartyDevices.Vibration.Members.WriteSettings` | BOOL | `hmicmd.bwriteconfig` | `ThirdPartyDeviceSymbols` | Write | Setting > Manual > Vibration | `WriteSettings` | No |
| `ThirdPartyDevices.Weighing.Instances[1].Path` | block | `MAIN.weighing.weighingdata[1]` | `ThirdPartyDeviceSymbols` | block path | Setting > Manual > Weighing | device selector | the block of the device |
| `ThirdPartyDevices.Weighing.Members.AlarmActive` | BOOL | `alarm.com_alarm` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Weighing | `AlarmActive` | Follow |
| `ThirdPartyDevices.Weighing.Members.AlarmCode` | UDINT | `alarm.errorid` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Weighing | `AlarmCode` | Follow |
| `ThirdPartyDevices.Weighing.Members.AlarmDetail` | STRING(100) | `alarm.errordescription` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Weighing | `AlarmDetail` | Follow |
| `ThirdPartyDevices.Weighing.Members.AlarmText` | STRING(100) | `alarm.alarmdescription` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Weighing | `AlarmText` | Follow |
| `ThirdPartyDevices.Weighing.Members.AutoMode` | BOOL | `in.automode` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Weighing | `AutoMode` | Follow |
| `ThirdPartyDevices.Weighing.Members.BaudRateText` | STRING(50) | *blank: not in the PLC yet* | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Weighing | `BaudRateText` | Follow |
| `ThirdPartyDevices.Weighing.Members.Busy` | BOOL | `status.bbusy` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Weighing | `Busy` | Follow |
| `ThirdPartyDevices.Weighing.Members.CalibBusy` | BOOL | `status.bcalibbusy` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Weighing | `CalibBusy` | Follow |
| `ThirdPartyDevices.Weighing.Members.CalibDone` | BOOL | `status.bcalibdone` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Weighing | `CalibDone` | Follow |
| `ThirdPartyDevices.Weighing.Members.Calibrate` | BOOL | `hmicmd.bcalib` | `ThirdPartyDeviceSymbols` | Write | Setting > Manual > Weighing | `Calibrate` | No |
| `ThirdPartyDevices.Weighing.Members.CommError` | BOOL | `status.berror` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Weighing | `CommError` | Follow |
| `ThirdPartyDevices.Weighing.Members.Connected` | BOOL | `status.bconnect` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Weighing | `Connected` | Follow |
| `ThirdPartyDevices.Weighing.Members.Fail` | BOOL | `out.bfail` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Weighing | `Fail` | Follow |
| `ThirdPartyDevices.Weighing.Members.LastReply` | STRING(80) | `status.sreply` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Weighing | `LastReply` | Follow |
| `ThirdPartyDevices.Weighing.Members.MaxWeight` | LREAL | `par.maxweight` | `ThirdPartyDeviceSymbols` | Write, read back | Setting > Manual > Weighing | `MaxWeight` | Follow |
| `ThirdPartyDevices.Weighing.Members.MinWeight` | LREAL | `par.minweight` | `ThirdPartyDeviceSymbols` | Write, read back | Setting > Manual > Weighing | `MinWeight` | Follow |
| `ThirdPartyDevices.Weighing.Members.ParityText` | STRING(50) | *blank: not in the PLC yet* | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Weighing | `ParityText` | Follow |
| `ThirdPartyDevices.Weighing.Members.Pass` | BOOL | `out.bpass` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Weighing | `Pass` | Follow |
| `ThirdPartyDevices.Weighing.Members.ReadMode` | INT | `config.command` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Weighing | `ReadMode` | Follow |
| `ThirdPartyDevices.Weighing.Members.ReadOnce` | BOOL | `hmicmd.bread` | `ThirdPartyDeviceSymbols` | Write | Setting > Manual > Weighing | `ReadOnce` | No |
| `ThirdPartyDevices.Weighing.Members.Reset` | BOOL | `hmicmd.breset` | `ThirdPartyDeviceSymbols` | Write | Setting > Manual > Weighing | `Reset` | No |
| `ThirdPartyDevices.Weighing.Members.Stable` | BOOL | `status.bstable` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Weighing | `Stable` | Follow |
| `ThirdPartyDevices.Weighing.Members.StableTimeout` | TIME | `config.tstabletimeout` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Weighing | `StableTimeout` | Follow |
| `ThirdPartyDevices.Weighing.Members.Stop` | BOOL | `hmicmd.boff` | `ThirdPartyDeviceSymbols` | Write | Setting > Manual > Weighing | `Stop` | No |
| `ThirdPartyDevices.Weighing.Members.Tare` | BOOL | `hmicmd.bzero` | `ThirdPartyDeviceSymbols` | Write | Setting > Manual > Weighing | `Tare` | No |
| `ThirdPartyDevices.Weighing.Members.Unstable` | BOOL | `status.bunstable` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Weighing | `Unstable` | Follow |
| `ThirdPartyDevices.Weighing.Members.Weigh` | BOOL | `hmicmd.bon` | `ThirdPartyDeviceSymbols` | Write | Setting > Manual > Weighing | `Weigh` | No |
| `ThirdPartyDevices.Weighing.Members.WeighDone` | BOOL | `out.bweighdone` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Weighing | `WeighDone` | Follow |
| `ThirdPartyDevices.Weighing.Members.Weight` | LREAL | `status.Actualweight` | `ThirdPartyDeviceSymbols` | Read | Setting > Manual > Weighing | `Weight` | Follow |
| `UnitRecord.CycleTime` | REAL | *blank: not in the PLC yet* | `UnitRecordSymbols` | Read | Data | Unit rows, HIVE payload | No (read at unit done) |
| `UnitRecord.FailureCode` | STRING | *blank: not in the PLC yet* | `UnitRecordSymbols` | Read | Data | Unit rows, HIVE payload | No (read at unit done) |
| `UnitRecord.FixtureId` | STRING | *blank: not in the PLC yet* | `UnitRecordSymbols` | Read | Data | Unit rows, HIVE payload | No (read at unit done) |
| `UnitRecord.Iteration` | INT | *blank: not in the PLC yet* | `UnitRecordSymbols` | Read | Data | Unit rows, HIVE payload | No (read at unit done) |
| `UnitRecord.Pass` | BOOL | *blank: not in the PLC yet* | `UnitRecordSymbols` | Read | Data | Unit rows, HIVE payload | No (read at unit done) |
| `UnitRecord.Station` | INT | *blank: not in the PLC yet* | `UnitRecordSymbols` | Read | Data | Unit rows, HIVE payload | No (read at unit done) |
| `UnitRecord.Tossing` | BOOL | *blank: not in the PLC yet* | `UnitRecordSymbols` | Read | Data | Unit rows, HIVE payload | No (read at unit done) |

### 35.2 Variables that the library builds itself

These names are **not** in `PlcSymbols.json`. `Id` comes from the device's JSON file.

| PLC Variable | Data Type | PLC Location/Symbol | C# Mapping | Read/Write | UI Screen | UI Control | Subscription |
|---|---|---|---|---|---|---|---|
| Servo command | struct members | `MAIN.servocall.servoItf[Id].HMI_CMD.*` | `AxisServo` | Write | Manual > Axis; Recipe > Gantry | Enable, Home, Jog, Move, Stop, Clear error | No |
| Servo status | struct | `MAIN.servocall.servo[Id].HMI_DISPLAY` | `SERVO_SD_HMI_DISPLAY` | Read | the same | Position, state lamps | Follow |
| Stepper command | BOOL members | `MAIN.steppercall.stepperdata[Id].hmicmd.*` | `IOStepper`, `TwincatStepperAdapter` | Write | Manual > IO Stepper | Enable, Forward, Reverse, Stop | No |
| Stepper velocity | number, % | `MAIN.steppercall.stepperdata[Id].par.fMvelocity` | `IOStepper.ManualVelocity` | Read / Write | Manual > IO Stepper | Velocity | No |
| Stepper status | struct | `MAIN.steppercall.stepperdata[Id].status` | `ST_STEPPER_STATUS` | Read | Manual > IO Stepper | Device Status | Follow |
| Cylinder command | BOOL | `MAIN.cylindercall.CylinderData[Id].hmicmd.work` / `.home` | `Cylinder` | Write | Manual > Cylinder | Extend, Retract | No |
| Cylinder status | struct | block of `CylinderData[Id]` | `typeCylFBIn` | Read | Manual > Cylinder | Sensor lamps | Follow |
| Vacuum command | BOOL | `MAIN.vaccumcall.vacuumdata[Id].hmicmd.vacuum` / `.blow` | `Vacuum` | Write | Manual > Vacuum | Vacuum, Blow | No |
| Vacuum status | struct | `MAIN.vaccumcall.vacuumdata[Id]` | `typeVacFB` | Read | Manual > Vacuum | Feedback | Follow |
| Camera command | members | `MAIN.visioncall.VisionData[Id].hmicmd.*` | `Vision`, `TcpDevice` | Write | Manual > CCD | Connect, Trigger, Disconnect | No |
| Camera status | struct | `MAIN.visioncall.VisionData[Id].status` | `typeVisionFBstatus` | Read | Manual > CCD, Home | Connection | Watch |
| Scanner command | members | `MAIN.scannercall.ScannerData[Id].hmicmd.*` | `Scanner`, `TcpDevice` | Write | Manual > Scanner | Connect, Trigger, Disconnect | No |
| Scanner status | struct | `MAIN.scannercall.ScannerData[Id].status` | `typeScnFBstatus` | Read | Manual > Scanner, Home | Connection | Watch |
| Digital inputs | ARRAY[1..225] OF BOOL | `GVL_Inputs.Inputs` | `TwincatDeviceIOService` | Read | I/O Diagnostics, Home | Input lamps | No: read every 200 ms while visible |
| Digital outputs | ARRAY[1..188] OF BOOL | `GVL_Outputs.Outputs` | `TwincatDeviceIOService` | Read / Write | I/O Diagnostics, Door Lock | Output switches | No: read every 200 ms while visible |
| Robot inputs, outputs | structs | `Robot{Id}_hw_IO_GVL.hwInputs` / `.hwOutputs` | `TwincatRobotIOService` | Read / Write (BOOL outputs) | Manual > Robot | Lamps, switches | No: read every 200 ms while visible |

The library writes these members for a servo (`AxisServo.cs`):

| Action | Members of `HMI_CMD` |
|---|---|
| Enable, disable | `bSERVO_ENABLE`, `bSERVO_DISABLE` |
| Clear error | `bCLEAR_ERROR` |
| Home | `uHOME_CMD.bHOME_CMD`, `uHOME_CMD.rHOME_VELOCITY` |
| Stop | `uHOME_CMD.bSTOP` |
| Jog | `uJOG_CMD.bSERVO_JOG_FOR`, `uJOG_CMD.bSERVO_JOB_BAC` (spelled like this in the PLC), `rJOG_VELOCITY`, `rAcc`, `rDec` |
| Move absolute | `uABS_CMD.bABS_MOVE_CMD`, `rABS_POSITION`, `rABS_VELOCITY`, `rAcc`, `rDec` |
| Move relative | `uREL_CMD.bREL_MOVE_CMD`, `rREL_POSITION`, `rREL_VELOCITY` |

---

## 36. UI Control Mapping Master Sheet

### How to read it

- One table per view, 47 views, taken from the XAML: every control with a command, an event, a binding of its own or a name.
- **Control Name** is `x:Name`, the visible text or the tooltip. Icon-only buttons are shown as "(... icon)".
- **Event Handler**: `XCommand → Class.Method`, a code-behind event, or `On...Changed` for a value change. `N/A (binding only)` means that the control only shows or stores a value.
- **Backend Method** is what the handler itself calls. When it calls another method of the ViewModel first, follow it in the class.
- **TwinCAT Variable** N/A: this control does not write to the PLC. Live values of the view are named above the table. `…CNC_Ch[n]` stands for `GVL_Channel_Interface.CNCData.CNC_Ch[n]`.

### 36.0 Buttons of the five third-party device tabs

`PlcDevicePanelView` draws the buttons from lists in `ThirdPartyDeviceViewModels.cs`. All are sent with `IPlcDeviceService`.

| Tab | Button or switch | Map key | TwinCAT member |
|---|---|---|---|
| Dispenser | Read status | `ReadStatus` | `hmicmd.breadstatus` |
| Dispenser | Start | `Start` | `hmicmd.bstart` |
| Dispenser | Stop | `Stop` | `hmicmd.bstop` |
| Dispenser | Reset error | `Reset` | `hmicmd.breset` |
| Dispenser | Recipe (file) no. (setting) | `Recipe` | `hmicmd.recipe` |
| Dispenser | Mixing ratio (setting) | `Ratio` | `hmicmd.mixing_ratio` |
| Dispenser | Time (setting) | `Time` | `hmicmd.time_mode` |
| Dispenser | Volume (setting) | `Volume` | `hmicmd.volume_mode` |
| Dispenser | Speed (setting) | `Speed` | `hmicmd.auto_speed` |
| Weighing | Weigh | `Weigh` | `hmicmd.bon` |
| Weighing | Read | `ReadOnce` | `hmicmd.bread` |
| Weighing | Tare / zero | `Tare` | `hmicmd.bzero` |
| Weighing | Stop | `Stop` | `hmicmd.boff` |
| Weighing | Reset error | `Reset` | `hmicmd.breset` |
| Weighing | Calibration | `Calibrate` | `hmicmd.bcalib` |
| Vibration | Monitoring | `Monitoring` | `hmicmd.breaddata` |
| Vibration | Scale factor (setting) | `ScaleFactor` | `par.fscale` |
| Chiller | ON | `On` | `hmicmd.bon` |
| Chiller | OFF | `Off` | `hmicmd.boff` |
| Chiller | Reset error | `Reset` | `hmicmd.breset` |
| Chiller | Minimum temperature (setting) | `MinTemperature` | `par.fmintemp` |
| Chiller | Maximum temperature (setting) | `MaxTemperature` | `par.fmaxtemp` |
| Chiller | Tolerance (setting) | `Tolerance` | `par.ftolerance` |
| Laser | Zero | `Zero` | `hmicmd.bzero` |
| Laser | Clear zero | `ClearZero` | `hmicmd.bclearzero` |
| Laser | Reset | `Reset` | **no entry in the map: not available** |

### 36.1 AlarmPopup

File: `Nova.Hive/Dialogs/AlarmPopup.xaml`. View model or class: `AlarmPopup`. Live PLC source: `GVL_Alarm.fbAlarmManager.aAlarms`.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| ✕ | Button | Closes the window | Click=CloseButton_Click (code-behind) | N/A | N/A |
| RepairActionBox | ComboBox | Lets the user choose one of the items | N/A (binding only) | N/A | N/A |
| ChangeDetailBox | TextBox | Shows or edits `ChangeDetailBox` | TextChanged=ChangeDetailBox_TextChanged (code-behind) | N/A | N/A |
| Mute | Button | Mutes the sound | Click=MuteButton_Click (code-behind) | N/A | N/A |
| Confirm | Button | Confirms the alarm | Click=ConfirmButton_Click (code-behind) | N/A | N/A |

### 36.2 ChoiceDialog

File: `Nova.Hive/Dialogs/ChoiceDialog.xaml`. View model or class: `ChoiceDialog`.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| Cancel | Button | Closes or stops editing without a change | Click=CancelButton_Click (code-behind) | N/A | N/A |
| OK | Button | Accepts the choice | Click=OkButton_Click (code-behind) | N/A | N/A |

### 36.3 HiveStateDialog

File: `Nova.Hive/Dialogs/HiveStateDialog.xaml`. View model or class: `HiveStateDialog`.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| Running | Button | Action: running (no comment in the code) | Click=Running_Click (code-behind) | N/A | N/A |
| Planned downtime | Button | Action: planned downtime (no comment in the code) | Click=PlannedDowntime_Click (code-behind) | N/A | N/A |
| Manual downtime | Button | Action: manual downtime (no comment in the code) | Click=ManualDowntime_Click (code-behind) | N/A | N/A |
| Cancel | Button | Closes or stops editing without a change | Click=Cancel_Click (code-behind) | N/A | N/A |

### 36.4 ManualDowntimeDialog

File: `Nova.Hive/Dialogs/ManualDowntimeDialog.xaml`. View model or class: `ManualDowntimeDialog`.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| StepOptionList | ListBox | Shows the list `?` | SelectionChanged=StepOptionList_SelectionChanged (code-behind) | N/A | N/A |
| GeneratedCodeBox | TextBox | Shows or edits `GeneratedCodeBox` | N/A (binding only) | N/A | N/A |
| IndexCombo | ComboBox | Lets the user choose one of the items | SelectionChanged=IndexOrRepair_SelectionChanged (code-behind) | N/A | N/A |
| RepairCombo | ComboBox | Lets the user choose one of the items | SelectionChanged=IndexOrRepair_SelectionChanged (code-behind) | N/A | N/A |
| GeneratedDetailBox | TextBox | Shows or edits `GeneratedDetailBox` | N/A (binding only) | N/A | N/A |
| CategoryCombo | ComboBox | Lets the user choose one of the items | SelectionChanged=CategoryCombo_SelectionChanged (code-behind) | N/A | N/A |
| ReasonList | ListBox | Shows the list `?` | SelectionChanged=ReasonList_SelectionChanged (code-behind) | N/A | N/A |
| DetailsBox | TextBox | Shows or edits `DetailsBox` | TextChanged=DetailsBox_TextChanged (code-behind) | N/A | N/A |
| Cancel | Button | Closes or stops editing without a change | Click=CancelButton_Click (code-behind) | N/A | N/A |
| < Back | Button | Action: back (no comment in the code) | Click=BackButton_Click (code-behind) | N/A | N/A |
| Next > | Button | Accepts the choice | Click=OkButton_Click (code-behind) | N/A | N/A |

### 36.5 OperatorDialog

File: `Nova.Hive/Dialogs/OperatorDialog.xaml`. View model or class: `OperatorDialog`.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| OperatorBox | TextBox | Shows or edits `OperatorBox` | PreviewKeyDown=OperatorBox_PreviewKeyDown, PreviewTextInput=OperatorBox_PreviewTextInput (code-behind) | N/A | N/A |
| Cancel | Button | Closes or stops editing without a change | Click=CancelButton_Click (code-behind) | N/A | N/A |
| OK | Button | Accepts the choice | Click=OkButton_Click (code-behind) | N/A | N/A |

### 36.6 PlannedDowntimeDialog

File: `Nova.Hive/Dialogs/PlannedDowntimeDialog.xaml`. View model or class: `PlannedDowntimeDialog`.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| ReasonList | ItemsControl | Shows the list `?` | N/A (binding only) | N/A | N/A |
| ReasonButton | RadioButton | Switches `Label` | Checked=Reason_Checked (code-behind) | N/A | N/A |
| DetailsBox | TextBox | Shows or edits `DetailsBox` | TextChanged=DetailsBox_TextChanged (code-behind) | N/A | N/A |
| Cancel | Button | Closes or stops editing without a change | Click=CancelButton_Click (code-behind) | N/A | N/A |
| OK | Button | Accepts the choice | Click=OkButton_Click (code-behind) | N/A | N/A |

### 36.7 ProcedureDialog

File: `Nova.Hive/Dialogs/ProcedureDialog.xaml`. View model or class: `ProcedureDialog`.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| Cancel | Button | Closes or stops editing without a change | Click=CancelButton_Click (code-behind) | N/A | N/A |
| CheckButton | Button | Action: check (no comment in the code) | Click=CheckButton_Click (code-behind) | N/A | N/A |
| OK | Button | Accepts the choice | Click=OkButton_Click (code-behind) | N/A | N/A |

### 36.8 CameraNeedleView

File: `Nova.Wpf.App/Calibrations/CameraNeedle/CameraNeedleView.xaml`. View model or class: `CameraNeedleCalibration` (parts of the view bind to: `CameraNeedleRow`).

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| Edit | Button | Starts editing | EditButton → `CameraNeedleCalibration.EditButtonPressed` | N/A | N/A |
| Cancel | Button | Closes or stops editing without a change | CancelButton → `CameraNeedleCalibration.CancelButtonPressed` | N/A | N/A |
| Save | Button | Checks and saves the edited values | SaveButton → `CameraNeedleCalibration.SaveButtonPressed` | `TwincatPlcConnection.SymbolSize`, `TwincatPlcConnection.WriteBytes`, `TwincatPlcConnection.WriteSymbol`, `TwincatPlcConnection.ReadSymbol` | `GVL_CalTeach.aCameraNeedle[n]`, `GVL_CalTeach.bSave` |
| Station | ComboBox | The station on screen. | N/A (binding only) | N/A | N/A |
| Taught | CheckBox | Switches `SelectedStation.Taught` | N/A (binding only) | N/A | N/A |
| SelectedStation.Rows | DataGrid | Shows the list `SelectedStation.Rows` | N/A (binding only) | N/A | N/A |
| Station | TextBox | Shows or edits `GlueX` | N/A (binding only) | N/A | N/A |
| Station | TextBox | Shows or edits `GlueY` | N/A (binding only) | N/A | N/A |
| Station | TextBox | Shows or edits `VisionX` | N/A (binding only) | N/A | N/A |
| Station | TextBox | Shows or edits `VisionY` | N/A (binding only) | N/A | N/A |

### 36.9 FiveAxisView

File: `Nova.Wpf.App/Calibrations/FiveAxis/FiveAxisView.xaml`. View model or class: `FiveAxisCalibrationTab` (parts of the view bind to: `FiveAxisTranslationRow`, `FiveAxisRotationRow`). Live PLC source: none on screen; the run reads `PlcToUi` ACS positions.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| Edit | Button | Starts editing | EditButton → `FiveAxisCalibrationTab.EditButtonPressed` | N/A | N/A |
| Cancel | Button | Closes or stops editing without a change | CancelButton → `FiveAxisCalibrationTab.CancelButtonPressed` | N/A | N/A |
| Save | Button | Checks and saves the edited values | SaveButton → `FiveAxisCalibrationTab.SaveButtonPressed` | N/A | N/A |
| Station | ComboBox | The station on screen, and the one Start runs on. | N/A (binding only) | N/A | N/A |
| Taught | CheckBox | Switches `SelectedStation.Taught` | N/A (binding only) | N/A | N/A |
| Start | Button | Action: start (no comment in the code) | StartButton → `FiveAxisCalibrationTab.StartButtonPressed` | `FiveAxisCalibration.Start` | the five CNC axes, through `IFiveAxisMotion` (`TwincatFiveAxisMotion`) |
| Stop | Button | Action: stop (no comment in the code) | StopButton → `FiveAxisCalibrationTab.StopButtonPressed` | `FiveAxisCalibration.Stop` | CNC axes `bSTOP`, channel `bCycleStop` and `bReset` |
| Reset | Button | Action: reset (no comment in the code) | ResetButton → `FiveAxisCalibrationTab.ResetButtonPressed` | `FiveAxisCalibration.Reset` | N/A |
| Plate spacing (mm) | TextBox | The dot spacing d of the calibration plate, mm. | N/A (binding only) | N/A | N/A |
| Image width (px) | TextBox | The camera image width, pixels. | N/A (binding only) | N/A | N/A |
| Image height (px) | TextBox | The camera image height, pixels. | N/A (binding only) | N/A | N/A |
| Save setup | Button | Action: save setup (no comment in the code) | SaveSetupButton → `FiveAxisCalibrationTab.SaveSetupButtonPressed` | N/A | N/A |
| SelectedStation.TranslationRows | DataGrid | Shows the list `SelectedStation.TranslationRows` | N/A (binding only) | N/A | N/A |
| Translation (point1 - point11) | TextBox | Shows or edits `X` | N/A (binding only) | N/A | N/A |
| Translation (point1 - point11) | TextBox | Shows or edits `Y` | N/A (binding only) | N/A | N/A |
| Translation (point1 - point11) | TextBox | Shows or edits `Z` | N/A (binding only) | N/A | N/A |
| SelectedStation.RotationRows | DataGrid | Shows the list `SelectedStation.RotationRows` | N/A (binding only) | N/A | N/A |
| Rotation (point12 - point36) | TextBox | Shows or edits `A` | N/A (binding only) | N/A | N/A |
| Rotation (point12 - point36) | TextBox | Shows or edits `C` | N/A (binding only) | N/A | N/A |
| Rotation (point12 - point36) | TextBox | Shows or edits `X` | N/A (binding only) | N/A | N/A |
| Rotation (point12 - point36) | TextBox | Shows or edits `Y` | N/A (binding only) | N/A | N/A |
| Rotation (point12 - point36) | TextBox | Shows or edits `Z` | N/A (binding only) | N/A | N/A |

### 36.10 NeedleModuleView

File: `Nova.Wpf.App/Calibrations/NeedleModule/NeedleModuleView.xaml`. View model or class: `NeedleModuleCalibration` (parts of the view bind to: `NeedleModuleRow`).

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| Edit | Button | Starts editing | EditButton → `NeedleModuleCalibration.EditButtonPressed` | N/A | N/A |
| Cancel | Button | Closes or stops editing without a change | CancelButton → `NeedleModuleCalibration.CancelButtonPressed` | N/A | N/A |
| Save | Button | Checks and saves the edited values | SaveButton → `NeedleModuleCalibration.SaveButtonPressed` | `TwincatPlcConnection.SymbolSize`, `TwincatPlcConnection.WriteBytes`, `TwincatPlcConnection.WriteSymbol`, `TwincatPlcConnection.ReadSymbol` | `GVL_CalTeach.aNeedleModule[n]`, `GVL_CalTeach.bSave` |
| SelectedStation | DataGrid | The station Start runs on (the Station box, and the selected row of the table). | N/A (binding only) | N/A | N/A |
| Taught | CheckBox | Switches `Taught` | N/A (binding only) | N/A | N/A |
| Save | TextBox | Shows or edits `X` | N/A (binding only) | N/A | N/A |
| Save | TextBox | Shows or edits `Y` | N/A (binding only) | N/A | N/A |
| Save | TextBox | Shows or edits `Z` | N/A (binding only) | N/A | N/A |

### 36.11 NinePointView

File: `Nova.Wpf.App/Calibrations/NinePoint/NinePointView.xaml`. Event-based page (section 39): all code is in `NinePointView.xaml.cs`; there is no view model. `NinePointTab` is an empty marker class. Live PLC source: `GVL_NinePoint.stStatus`, `MAIN.runmode.eMode`.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| StationBox | ComboBox | Chooses station 1 to 4 and reads its taught position | SelectionChanged → `NinePointView.StationBox_SelectionChanged` | `ReadPosition`, `TwincatPlcConnection.ReadSymbol` | `GVL_CalTeach.aNinePoint[station]` |
| XBox, YBox, ZBox | TextBox | Taught position X, Y, Z in mm; typed only while editing | N/A | Filled by `ReadPosition`, read by `SaveButton_Click` | `GVL_CalTeach.aNinePoint[station].rX`, `.rY`, `.rFovZ` |
| EditButton | Button | Starts editing | Click → `NinePointView.EditButton_Click` | N/A | N/A |
| CancelButton | Button | Ends editing and reads the position again | Click → `NinePointView.CancelButton_Click` | `ReadPosition` | `GVL_CalTeach.aNinePoint[station]` |
| SaveButton | Button | Checks the numbers, writes them, waits until the PLC has stored them (15 s at most) | Click → `NinePointView.SaveButton_Click` | `SaveToPlc`, `TwincatPlcConnection.WriteSymbol` | `GVL_CalTeach.aNinePoint[station]`, `bSave`, `bSaveDone`, `bSaveError`, `nSaveErrId` |
| StartButton | Button | Asks, then starts the run. **Moves the machine** | Click → `NinePointView.StartButton_Click` | `Pulse`, `WaitForStart` | `GVL_NinePoint.nStation`, `bStart` (pulse), `stStatus` |
| StopButton | Button | Ends the run now | Click → `NinePointView.StopButton_Click` | `SendStop`, `Pulse` | `GVL_NinePoint.bStop` (pulse) |
| ResetButton | Button | Clears the result | Click → `NinePointView.ResetButton_Click` | `Pulse` | `GVL_NinePoint.bReset` (pulse) |
| StatusText, FailText | TextBlock | State, point, points OK; the fail reason or why there is no connection | N/A | `ShowStatus` | `GVL_NinePoint.stStatus` |
| PositionProblemText | TextBlock | Why the taught position could not be read | N/A | `ReadPosition` | N/A |
| AutoHint | TextBlock | Shown while Start is not possible because the machine is not in AUTO with run mode Calibration | N/A | `ShowStatus` | `MAIN.runmode.eMode` |

### 36.12 StaticDynamicView

File: `Nova.Wpf.App/Calibrations/StaticDynamic/StaticDynamicView.xaml`. Event-based page (section 39): all code is in `StaticDynamicView.xaml.cs`; there is no view model. `StaticDynamicTab` is an empty marker class. Live PLC source: `GVL_StaticDynamic` (list in section 39.9), `MAIN.runmode.eMode`.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| StaticRadio, DynamicRadio | RadioButton | Static or Dynamic for the next Start | N/A | Read by `StartButton_Click` | `GVL_StaticDynamic.nMode` |
| IterationBox | TextBox | Number of vision commands, 1 to 999 | N/A | Read by `StartButton_Click` | `GVL_StaticDynamic.nIteration` |
| StartButton | Button | Checks the number, asks, starts the run. **Moves the machine** | Click → `StaticDynamicView.StartButton_Click` | `Pulse`, `WaitForStart`, `TwincatPlcConnection.WriteSymbol` | `GVL_StaticDynamic.nMode`, `nIteration`, `bStart` (pulse), `bBusy`, `bError`, `sStatus` |
| EndButton | Button | Finishes after the vision command now running | Click → `StaticDynamicView.EndButton_Click` | `Send`, `Pulse` | `GVL_StaticDynamic.bEnd` (pulse) |
| StopButton | Button | Ends the run now | Click → `StaticDynamicView.StopButton_Click` | `Send`, `Pulse` | `GVL_StaticDynamic.bStop` (pulse) |
| ReplyBox | TextBox (read only) | The last answer of the vision | N/A | `ShowStatus` | `GVL_StaticDynamic.sReply` |
| StatusText, ProgressText | TextBlock | Status text; vision commands OK and step | N/A | `ShowStatus` | `GVL_StaticDynamic.sStatus`, `nCount`, `nIteration`, `nStep`, `bDone`, `bError` |
| AutoHint | TextBlock | Shown while Start is not possible because the machine is not in AUTO with run mode Calibration | N/A | `ShowStatus` | `MAIN.runmode.eMode` |

### 36.13 LoginView

File: `Nova.Wpf.App/Views/Auth/LoginView.xaml`. View model or class: `LoginViewModel`.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| Cancel | Button | Abandons a Level 3 SI login that was never countersigned, so a half-open session is not left behind when the operator walks away. | CancelVerificationCommand → `LoginViewModel.CancelVerification` | N/A | N/A |

### 36.14 AppDialogView

File: `Nova.Wpf.App/Views/Dialogs/AppDialogView.xaml`. View model or class: `AppDialogView`.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| SecondaryButtonText | Button | Action: on secondary click (no comment in the code) | Click=OnSecondaryClick (code-behind) | N/A | N/A |
| PrimaryButtonText | Button | Action: on primary click (no comment in the code) | Click=OnPrimaryClick (code-behind) | N/A | N/A |

### 36.15 GlueAlertWindow

File: `Nova.Wpf.App/Views/Dialogs/GlueAlertWindow.xaml`. View model or class: `GlueAlertWindow`.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| Mute | Button | Mutes the sound | Click=MuteButton_Click (code-behind) | N/A | N/A |
| Close | Button | Closes the window | Click=CloseButton_Click (code-behind) | N/A | N/A |

### 36.16 AudioAlarmView

File: `Nova.Wpf.App/Views/Pages/Audio/AudioAlarmView.xaml`. View model or class: `AudioAlarmViewModel`.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| Start Time: | DateTimePicker | Shows `Start Time:` | N/A (binding only) | N/A | N/A |
| End Time: | DateTimePicker | Shows `End Time:` | N/A (binding only) | N/A | N/A |
| Query | Button | Reads the window and rebuilds all three panels from the one result set. | QueryCommand → `AudioAlarmViewModel.QueryAsync` | `IAlarmLogRepository.QueryAsync`, `IErrorCodeCatalog.Translate` | N/A |
| Save | Button | Slide 56's Save button. Writes the alarm table exactly as displayed. | SaveCommand → `AudioAlarmViewModel.Save` | `ICsvExportService.Export` | N/A |
| DowntimeTop10 | ItemsControl | Shows the list `DowntimeTop10` | N/A (binding only) | N/A | N/A |
| DowntimePieSeries | PieChart | Draws `DowntimePieSeries` | N/A (binding only) | N/A | N/A |
| DurationSeries | CartesianChart | Draws `DurationSeries` | N/A (binding only) | N/A | N/A |
| AlarmRows | DataGrid | Shows the list `AlarmRows` | N/A (binding only) | N/A | N/A |

### 36.17 AudioConfigView

File: `Nova.Wpf.App/Views/Pages/Audio/AudioConfigView.xaml`. View model or class: `AudioConfigViewModel` (parts of the view bind to: `SpecLimitRow`).

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| SelectedSection | ListBox | Shows the list `SelectedSection` | `OnSelectedSectionChanged` (selection or value change) | N/A | N/A |
| SpecLimitRows | ItemsControl | Shows the list `SpecLimits` | N/A (binding only) | N/A | N/A |
| USL | TextBox | Shows or edits `LowerLimit` | N/A (binding only) | N/A | N/A |
| USL | TextBox | Shows or edits `UpperLimit` | N/A (binding only) | N/A | N/A |
| Edit | Button | Action: begin edit (no comment in the code) | EditCommand → `AudioConfigViewModel.BeginEdit` | N/A | N/A |
| Cancel | Button | Action: cancel edit (no comment in the code) | CancelCommand → `AudioConfigViewModel.CancelEdit` | `IMachineSettingsService.LoadAeLimitsDynamic` | N/A |
| Save | Button | Slide 58's Save: validates every row, then writes LSL/USL back into the AE production limits file. | SaveCommand → `AudioConfigViewModel.SaveEdit` | `IMachineSettingsService.SaveAeLimitsDynamic`, `IMachineSettingsService.LoadAeLimitsDynamic` | N/A |

### 36.18 AudioDataView

File: `Nova.Wpf.App/Views/Pages/Audio/AudioDataView.xaml`. View model or class: `AudioDataViewModel` (parts of the view bind to: `GantryDosageRow`).

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| SelectedView | ListBox | Shows the list `SelectedView` | `OnSelectedViewChanged` (selection or value change) | N/A | N/A |
| From: | DateTimePicker | Shows `From:` | N/A (binding only) | N/A | N/A |
| To: | DateTimePicker | Shows `To:` | N/A (binding only) | N/A | N/A |
| Refresh | Button | Action: refresh (no comment in the code) | RefreshCommand → `AudioDataViewModel.RefreshAsync` | `IProductionRepository.GetProductionRecordsAsync` | N/A |
| Export | Button | Slide 59's Export: writes the tab in front, all of it, not just the rows on screen. | ExportCommand → `AudioDataViewModel.Export` | `ICsvExportService.Export` | N/A |
| TopSeries | CartesianChart | Top chart. I/O: output CT per shift. | N/A (binding only) | N/A | N/A |
| BottomSeries | CartesianChart | Bottom chart. I/O: output per shift. | N/A (binding only) | N/A | N/A |
| Units | DataGrid | Shows the list `Units` | N/A (binding only) | N/A | N/A |
| Product | ComboBox | Lets the user choose one of the items | `OnSelectedAxisProductChanged` (selection or value change) | N/A | N/A |
| Station ID | ComboBox | Lets the user choose one of the items | `OnSelectedAxisStationChanged` (selection or value change) | N/A | N/A |
| Axis: | ComboBox | Lets the user choose one of the items | `OnSelectedAxisNameChanged` (selection or value change) | N/A | N/A |
| Point Name: | ComboBox | Lets the user choose one of the items | `OnSelectedAxisPointChanged` (selection or value change) | N/A | N/A |
| AxisRows | DataGrid | The coordinates of the selected point and axis, newest first. | N/A (binding only) | N/A | N/A |
| SelectedAxisSummary | DataGrid | Picking a row in the analysis table picks its point and axis, and the other way round. | `OnSelectedAxisSummaryChanged` (selection or value change) | N/A | N/A |
| AxisSeries | CartesianChart | Draws `AxisSeries` | N/A (binding only) | N/A | N/A |
| FrontGluePath | ListBox | Shows the list `FrontGluePath` | `OnFrontGluePathChanged` (selection or value change) | N/A | N/A |
| FrontGlueSeries | CartesianChart | Draws `FrontGlueSeries` | N/A (binding only) | N/A | N/A |
| RearGluePath | ListBox | Shows the list `RearGluePath` | `OnRearGluePathChanged` (selection or value change) | N/A | N/A |
| RearGlueSeries | CartesianChart | Draws `RearGlueSeries` | N/A (binding only) | N/A | N/A |
| RegressionGantry | ListBox | Shows the list `RegressionGantry` | `OnRegressionGantryChanged` (selection or value change) | N/A | N/A |
| RegressionPath | ListBox | Shows the list `RegressionPath` | `OnRegressionPathChanged` (selection or value change) | N/A | N/A |
| RegressionSeries | CartesianChart | Draws `RegressionSeries` | N/A (binding only) | N/A | N/A |
| GlueWeighings | DataGrid | The raw data table, newest first. | N/A (binding only) | N/A | N/A |
| Edit | Button | Level 2 and up, once the settings have been read (built by hand: the toolkit's CanExecute needs C# 9). | EditWeighingSettingsCommand → `AudioDataViewModel.EditWeighingSettings` | N/A | N/A |
| Cancel | Button | Action: cancel weighing settings (no comment in the code) | CancelWeighingSettingsCommand → `AudioDataViewModel.CancelWeighingSettings` | N/A | N/A |
| Save | Button | Action: save weighing settings (no comment in the code) | SaveWeighingSettingsCommand → `AudioDataViewModel.SaveWeighingSettingsAsync` | `IDispenserDataService.SaveWeighingSettingsAsync` | Glue.WeighingSettings.* (blank in the map) |
| WeighByTime | CheckBox | Switches `WeighByTime` | N/A (binding only) | N/A | N/A |
| Weighing frequency | TextBox | Edited in hours, as the slide states it; kept in minutes. | N/A (binding only) | N/A | N/A |
| Weighing times | TextBox | Shows or edits `WeighShots` | N/A (binding only) | N/A | N/A |
| Calibration frequency | TextBox | Shows or edits `CalibrationHours` | N/A (binding only) | N/A | N/A |
| WeighByUnitCount | CheckBox | Switches `WeighByUnitCount` | N/A (binding only) | N/A | N/A |
| Weighing by unit count | TextBox | Shows or edits `WeighIntervalUnits` | N/A (binding only) | N/A | N/A |
| Shift start | CheckBox | Switches `WeighAtShiftStart` | N/A (binding only) | N/A | N/A |
| Shift end | CheckBox | Switches `WeighAtShiftEnd` | N/A (binding only) | N/A | N/A |
| Nozzles | ItemsControl | Shows the list `Nozzles` | N/A (binding only) | N/A | N/A |
| NozzleLegend | ItemsControl | Shows the list `NozzleLegend` | N/A (binding only) | N/A | N/A |
| GlueCartridges | ItemsControl | Shows the list `GlueCartridges` | N/A (binding only) | N/A | N/A |
| PotLife | ItemsControl | Shows the list `PotLife` | N/A (binding only) | N/A | N/A |
| GlueLegend | ItemsControl | Shows the list `GlueLegend` | N/A (binding only) | N/A | N/A |
| Edit | Button | Level 2 and up, once the settings have been read. | EditGlueControlCommand → `AudioDataViewModel.EditGlueControl` | N/A | N/A |
| Cancel | Button | Action: cancel glue control (no comment in the code) | CancelGlueControlCommand → `AudioDataViewModel.CancelGlueControl` | N/A | N/A |
| Save | Button | Action: save glue control (no comment in the code) | SaveGlueControlCommand → `AudioDataViewModel.SaveGlueControlAsync` | `IDispenserDataService.SaveGlueControlSettingsAsync` | N/A |
| DosageRows | ItemsControl | Shows the list `DosageRows` | N/A (binding only) | N/A | N/A |
| Short purge, per purge (g) | TextBox | Shows or edits `CartridgeWeight` | N/A (binding only) | N/A | N/A |
| Short purge, per purge (g) | TextBox | Shows or edits `GluePerProduct` | N/A (binding only) | N/A | N/A |
| Short purge, per purge (g) | TextBox | Shows or edits `LongPurgeDose` | N/A (binding only) | N/A | N/A |
| Short purge, per purge (g) | TextBox | Shows or edits `ShortPurgeDose` | N/A (binding only) | N/A | N/A |
| Low-glue threshold (%) | TextBox | Shows or edits `LowGluePercent` | N/A (binding only) | N/A | N/A |
| Change-glue threshold (%) | TextBox | Shows or edits `EmptyGluePercent` | N/A (binding only) | N/A | N/A |
| Pot-life threshold (h) | TextBox | Shows or edits `PotLifeWarningHours` | N/A (binding only) | N/A | N/A |
| Nozzle warning (h) | TextBox | Shows or edits `NozzleWarningHours` | N/A (binding only) | N/A | N/A |
| Nozzle critical (h) | TextBox | Shows or edits `NozzleCriticalHours` | N/A (binding only) | N/A | N/A |
| SelectedBucket | ListBox | Shows the list `SelectedBucket` | `OnSelectedBucketChanged` (selection or value change) | N/A | N/A |
| IoSummary | ItemsControl | Shows the list `IoSummary` | N/A (binding only) | N/A | N/A |
| TossingSummary | ItemsControl | Shows the list `TossingSummary` | N/A (binding only) | N/A | N/A |

### 36.19 AudioHomeView

File: `Nova.Wpf.App/Views/Pages/Audio/AudioHomeView.xaml`. View model or class: `AudioHomeViewModel` (parts of the view bind to: `SensorGroupRow`, `SensorTileRow`). Live PLC source: connection states, digital inputs, `Parameters` (blank in the map).

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| StateChangeSeries | CartesianChart | Draws `StateChangeSeries` | N/A (binding only) | N/A | N/A |
| Open Alarm page › | Button | Action: show alarm page (no comment in the code) | ShowAlarmPageCommand → `AudioHomeViewModel.ShowAlarmPage` | `INavigationService.NavigateTo` | N/A |
| Open the Alarm page | Button | Action: show alarm page (no comment in the code) | ShowAlarmPageCommand → `AudioHomeViewModel.ShowAlarmPage` | `INavigationService.NavigateTo` | N/A |
| ErrorStatistics | ItemsControl | Shows the list `ErrorStatistics` | N/A (binding only) | N/A | N/A |
| Open the Data page | Button | Slide 54: clicking the I/O summary jumps to the Data tab, clicking the error panel jumps to the Alarm tab. | ShowDataPageCommand → `AudioHomeViewModel.ShowDataPage` | `INavigationService.NavigateTo` | N/A |
| IoSummary | ItemsControl | Shows the list `IoSummary` | N/A (binding only) | N/A | N/A |
| Parameters | ItemsControl | Shows the list `Parameters` | N/A (binding only) | N/A | N/A |
| Open Main Software Path | Button | Slide 43: "Main SW path to show the path of the main SW, click to open the path" - the folder the running exe is in. | OpenMainSoftwarePathCommand → `AudioHomeViewModel.OpenMainSoftwarePath` | `ILogFolderService.OpenFolder` | N/A |
| Links | ItemsControl | Shows the list `Links` | N/A (binding only) | N/A | N/A |
| Machine Log | Button | Slide 43: "Click Machine log and HIVE log to open the path of the log files". | OpenMachineLogCommand → `AudioHomeViewModel.OpenMachineLog` | `ILogFolderService.OpenFolder` | N/A |
| HIVE Log | Button | Action: open hive log (no comment in the code) | OpenHiveLogCommand → `AudioHomeViewModel.OpenHiveLog` | `ILogFolderService.OpenFolder` | N/A |
| Sensor Connection › | Button | Action: open sensor dashboard (no comment in the code) | OpenSensorDashboardCommand → `AudioHomeViewModel.OpenSensorDashboard` | `ISensorService.ReadSensors`, `ISensorService.ReadLocations` | N/A |
| ‹ Back to Home | Button | Action: close sensor dashboard (no comment in the code) | CloseSensorDashboardCommand → `AudioHomeViewModel.CloseSensorDashboard` | N/A | N/A |
| SensorGroups | ItemsControl | Sensors grouped by the location they watch. | N/A (binding only) | N/A | N/A |
| Sensors | ItemsControl | Shows the list `Sensors` | N/A (binding only) | N/A | N/A |
| Toggle Sensor | Button | Slide 55: "Only non-critical sensor can be disabled by manually". | ToggleSensorCommand → `AudioHomeViewModel.ToggleSensorAsync` | `ISensorService.SetDisabledAsync`, `ISensorService.ReadSensors`, `ISensorService.ReadLocations` | SensorDisable.Array (blank in the map) |
| UnitLocations | ItemsControl | Slide 55: "Unit at location A" / "No units at location B". | N/A (binding only) | N/A | N/A |
| Devices | ItemsControl | The machine's communication devices (PLC, CCDs, scanners) and whether each is connected. | N/A (binding only) | N/A | N/A |

### 36.20 AudioSettingsView

File: `Nova.Wpf.App/Views/Pages/Audio/AudioSettingsView.xaml`. View model or class: `AudioSettingsViewModel` (parts of the view bind to: `HardwareSettingRow`, `AccessControlTabViewModel`, `AccessRecordRow`, `ValveModelTabViewModel`, `GantryValveRow`, `HiveControlTabViewModel`, `PictureQtyTabViewModel`, `PdataMappingTabViewModel`, `PdataFieldItem`). Live PLC source: Door Lock tab: `GVL_Outputs.Outputs[i]`.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| SelectedTab | ListBox | Shows the list `SelectedTab` | `OnSelectedTabChanged` (selection or value change) | N/A | N/A |
| Site: | ComboBox | Lets the user choose one of the items | `OnSiteChanged` (selection or value change) | N/A | N/A |
| Prod Type: | ComboBox | Lets the user choose one of the items | `OnProductTypeChanged` (selection or value change) | N/A | N/A |
| Line: | ComboBox | Lets the user choose one of the items | `OnLineChanged` (selection or value change) | N/A | N/A |
| Station: | ComboBox | Lets the user choose one of the items | `OnStationChanged` (selection or value change) | N/A | N/A |
| Machine#: | ComboBox | Lets the user choose one of the items | `OnMachineNumberChanged` (selection or value change) | N/A | N/A |
| Language: | ComboBox | Lets the user choose one of the items | `OnLanguageChanged` (selection or value change) | N/A | N/A |
| Change Config | Button | Slide 63's hardware dialog - remote qualification on/off and a hardware type per subsystem, behind "Click to popup window for hardware configuration (Admin access required)". | ChangeConfigCommand → `AudioSettingsViewModel.ChangeConfig` | N/A | N/A |
| Revert | Button | Action: revert (no comment in the code) | RevertCommand → `AudioSettingsViewModel.Revert` | N/A | N/A |
| Save | Button | Checks and saves the edited values | SaveCommand → `AudioSettingsViewModel.Save` | `IStationProfileService.Save` | N/A |
| ON | RadioButton | The dialog's Remote Qualification choice. | N/A (binding only) | N/A | N/A |
| OFF (Default) | RadioButton | The OFF radio button's side of RemoteQualificationDraft. | N/A (binding only) | N/A | N/A |
| HardwareRows | ItemsControl | One row per subsystem, each with its type chosen from a closed list. | N/A (binding only) | N/A | N/A |
| SelectedType | ListBox | Shows the list `SelectedType` | N/A (binding only) | N/A | N/A |
| IsSelected | CheckBox | Switches `IsSelected` | N/A (binding only) | N/A | N/A |
| Cancel | Button | Action: cancel hardware config (no comment in the code) | CancelHardwareConfigCommand → `AudioSettingsViewModel.CancelHardwareConfig` | N/A | N/A |
| OK | Button | The dialog's OK (slide 63: "Click Load Config to save"). | ApplyHardwareConfigCommand → `AudioSettingsViewModel.ApplyHardwareConfig` | `IStationProfileService.Save` | N/A |
| TRUE (MES) | RadioButton | Switches `AccessControlWithMes` | `OnAccessControlWithMesChanged` (selection or value change) | N/A | N/A |
| FALSE (local list) | RadioButton | The FALSE radio button's side of AccessControlWithMes. | N/A (binding only) | N/A | N/A |
| Sent to MES with every badge check. Offered codes are listed under ProjectCodes in Data\Settings\AccessControl.json. | ComboBox | Lets the user choose one of the items | `OnProjectCodeChanged` (selection or value change) | N/A | N/A |
| Level 2 and 3 are signed out after this long with no input (slide 39: at most 5 minutes). | ComboBox | Lets the user choose one of the items | `OnAutomaticSignOutMinutesChanged` (selection or value change) | N/A | N/A |
| Revert | Button | Action: load settings (no comment in the code) | RevertSettingsCommand → `AccessControlTabViewModel.LoadSettings` | N/A | N/A |
| Save | Button | Action: save settings (no comment in the code) | SaveSettingsCommand → `AccessControlTabViewModel.SaveSettings` | `IAccessControlAdmin.SaveSettings` | N/A |
| Import CSV | Button | Action: import (no comment in the code) | ImportCommand → `AccessControlTabViewModel.Import` | `IFileDialogService.OpenFile`, `IAccessControlAdmin.ImportCsv` | N/A |
| Export CSV | Button | Action: export (no comment in the code) | ExportCommand → `AccessControlTabViewModel.Export` | `IFileDialogService.SaveFile`, `IAccessControlAdmin.ExportCsv` | N/A |
| Edit | Button | Starts editing | EditCommand → `AccessControlTabViewModel.Edit` | N/A | N/A |
| Add | Button | Action: add row (no comment in the code) | AddRowCommand → `AccessControlTabViewModel.AddRow` | N/A | N/A |
| Delete | Button | Action: delete row (no comment in the code) | DeleteRowCommand → `AccessControlTabViewModel.DeleteRow` | N/A | N/A |
| Cancel | Button | Closes or stops editing without a change | CancelCommand → `AccessControlTabViewModel.Cancel` | `IAccessControlAdmin.LoadRecords` | N/A |
| Save | Button | Checks and saves the edited values | SaveCommand → `AccessControlTabViewModel.Save` | `IAccessControlAdmin.SaveRecords`, `IAccessControlAdmin.LoadRecords` | N/A |
| SelectedRow | DataGrid | Shows the list `SelectedRow` | N/A (binding only) | N/A | N/A |
| Local access list | ComboBox | Lets the user choose one of the items | N/A (binding only) | N/A | N/A |
| Gantries | ItemsControl | Shows the list `Gantries` | N/A (binding only) | N/A | N/A |
| Valve model: | ComboBox | Lets the user choose one of the items | N/A (binding only) | N/A | N/A |
| Revert | Button | Action: load (no comment in the code) | RevertCommand → `ValveModelTabViewModel.Load` | N/A | N/A |
| Save | Button | Checks and saves the edited values | SaveCommand → `ValveModelTabViewModel.Save` | `IConsumableStore.SaveGantry` | N/A |
| Reason: | ComboBox | Lets the user choose one of the items | N/A (binding only) | N/A | N/A |
| Disable HIVE | Button | Action: disable (no comment in the code) | DisableCommand → `HiveControlTabViewModel.Disable` | `IBadgePrompt.RequestSecondApproval`, `IHiveControl.SetEnabled` | N/A |
| Enable HIVE | Button | Action: enable (no comment in the code) | EnableCommand → `HiveControlTabViewModel.Enable` | `IHiveControl.SetEnabled` | N/A |
| Toggle Dry Run | Button | Action: toggle dry run (no comment in the code) | ToggleDryRunCommand → `HiveControlTabViewModel.ToggleDryRun` | `IHiveControl.SetDryRun` | N/A |
| Dispensing control | ComboBox | The value being edited; only 1 can be saved (0 is set by the check itself). | N/A (binding only) | N/A | N/A |
| Edit | Button | Starts editing | EditCommand → `PictureQtyTabViewModel.Edit` | `IBadgePrompt.RequestSecondApproval` | N/A |
| Cancel | Button | Action: stop editing (no comment in the code) | CancelCommand → `PictureQtyTabViewModel.StopEditing` | N/A | N/A |
| Save | Button | Checks and saves the edited values | SaveCommand → `PictureQtyTabViewModel.Save` | `IPictureQuantityCheck.EnableDispensing`, `IAppSession.Logout` | Process.PictureDispensingStop (blank in the map) |
| Enable Picture Quantity Check | CheckBox | "Enable Picture Quantity Check" (T5): Level 3 only. | N/A (binding only) | N/A | N/A |
| Records | DataGrid | Shows the list `Records` | N/A (binding only) | N/A | N/A |
| Search fields | TextBox | Shows or edits `SearchText` | `OnSearchTextChanged` (selection or value change) | N/A | N/A |
| Clear | Button | Action (no comment in the code) | ClearSearchCommand → `PdataMappingTabViewModel.(lambda)` | `IPdataMappingService.GetAvailableFields`, `IPdataMappingService.GetMachineNames` | N/A |
| Fields | ListBox | Shows the list `Fields` | N/A (binding only) | N/A | N/A |
| IsSelected | CheckBox | Switches `IsSelected` | `OnIsSelectedChanged` (selection or value change) | N/A | N/A |
| Import CSV | Button | Action: import csv (no comment in the code) | ImportCsvCommand → `PdataMappingTabViewModel.ImportCsv` | `IPdataMappingService.ImportFieldNamesFromCsv` | N/A |
| Machine: | ComboBox | Lets the user choose one of the items | `OnSelectedMachineChanged` (selection or value change) | N/A | N/A |
| Ignore Limits | CheckBox | Blanks Min/Max in the template. | N/A (binding only) | N/A | N/A |
| Preview | Button | Action: preview (no comment in the code) | PreviewCommand → `PdataMappingTabViewModel.Preview` | N/A | N/A |
| Clear All | Button | Action: clear all (no comment in the code) | ClearAllCommand → `PdataMappingTabViewModel.ClearAll` | N/A | N/A |
| Edit | Button | Starts editing | EditCommand → `PdataMappingTabViewModel.Edit` | N/A | N/A |
| Cancel | Button | Ends the edit and reloads the profile from the store, dropping what was typed. | CancelCommand → `PdataMappingTabViewModel.CancelEdit` | `IPdataMappingService.LoadMachineConfig` | N/A |
| Save | Button | Checks and saves the edited values | SaveCommand → `PdataMappingTabViewModel.Save` | `IPdataMappingService.SaveMachineConfig`, `IPdataMappingService.SaveQueryTemplate` | N/A |
| Rows | DataGrid | Shows the list `Rows` | N/A (binding only) | N/A | N/A |
| Show every key | CheckBox | Switches `ShowAllKeys` | N/A (binding only) | N/A | N/A |
| 2-Step Verification | Button | Action: verify (no comment in the code) | VerifyCommand → `HashKeyTabViewModel.Verify` | `IBadgePrompt.RequestSecondApproval` | N/A |
| File Path Setting | Button | Action (no comment in the code) | EditPathsCommand → `HashKeyTabViewModel.(lambda)` | `IHashKeyService.ReadAll`, `IHashKeyService.SavePaths`, `IFileDialogService.OpenFile` | N/A |
| Save | Button | Action: save paths (no comment in the code) | SavePathsCommand → `HashKeyTabViewModel.SavePaths` | `IHashKeyService.SavePaths`, `IHashKeyService.ReadAll` | N/A |
| Refresh all hash keys | Button | Action: refresh all (no comment in the code) | RefreshCommand → `HashKeyTabViewModel.RefreshAll` | `IHashKeyService.ReadAll` | N/A |
| Export all hash keys | Button | Action: export (no comment in the code) | ExportCommand → `HashKeyTabViewModel.Export` | `IFileDialogService.SaveFile`, `IHashKeyService.ExportCsv` | N/A |
| Cancel | Button | "Cancel all unsaved settings changes, that is: reload the settings that have taken effect." | CancelCommand → `HashKeyTabViewModel.Cancel` | `IHashKeyService.ReadAll` | N/A |
| Upload to MES | Button | Action: upload (no comment in the code) | UploadCommand → `HashKeyTabViewModel.UploadAsync` | `IHashKeyService.UploadToMesAsync`, `IAppSession.Logout`, `IHashKeyService.ReadAll` | N/A |
| VisibleRows | DataGrid | The rows on screen: every key, or only those with a file. | N/A (binding only) | N/A | N/A |
| Browse | Button | Action: browse (no comment in the code) | BrowseCommand → `HashKeyTabViewModel.Browse` | `IFileDialogService.OpenFile` | N/A |
| Clear | Button | Action: clear (no comment in the code) | ClearCommand → `HashKeyTabViewModel.Clear` | N/A | N/A |
| Editing language: | ComboBox | Lets the user choose one of the items | `OnSelectedLanguageChanged` (selection or value change) | N/A | N/A |
| Search key or text | TextBox | Shows or edits `SearchText` | `OnSearchTextChanged` (selection or value change) | N/A | N/A |
| Clear | Button | Action: clear search (no comment in the code) | ClearSearchCommand → `LocalizationEditorTabViewModel.ClearSearch` | N/A | N/A |
| Untranslated only | CheckBox | Switches `ShowUntranslatedOnly` | `OnShowUntranslatedOnlyChanged` (selection or value change) | N/A | N/A |
| Refresh | Button | Action: reload (no comment in the code) | ReloadCommand → `LocalizationEditorTabViewModel.Reload` | N/A | N/A |
| Edit | Button | Starts editing | EditCommand → `LocalizationEditorTabViewModel.Edit` | N/A | N/A |
| Cancel | Button | Discards unsaved edits by re-reading the files. | CancelCommand → `LocalizationEditorTabViewModel.Cancel` | N/A | N/A |
| Save | Button | Checks and saves the edited values | SaveCommand → `LocalizationEditorTabViewModel.Save` | N/A | N/A |
| Description of: | ComboBox | Lets the user choose one of the items | `OnSelectedSourceChanged` (selection or value change) | N/A | N/A |
| Type: | ComboBox | Lets the user choose one of the items | `OnSelectedTypeChanged` (selection or value change) | N/A | N/A |
| Refresh | Button | Action: reload (no comment in the code) | ReloadCommand → `ConfigDescriptionTabViewModel.Reload` | `IDescriptionService.FilePathOf`, `IDescriptionService.Load` | N/A |
| Edit | Button | Starts editing | EditCommand → `ConfigDescriptionTabViewModel.Edit` | N/A | N/A |
| Cancel | Button | Closes or stops editing without a change | CancelCommand → `ConfigDescriptionTabViewModel.Cancel` | `IDescriptionService.FilePathOf`, `IDescriptionService.Load` | N/A |
| Save | Button | Checks and saves the edited values | SaveCommand → `ConfigDescriptionTabViewModel.Save` | `IDescriptionService.Save`, `IDescriptionService.FilePathOf`, `IDescriptionService.Load` | N/A |
| Search by name, I/O address or description | TextBox | Shows or edits `SearchText` | `OnSearchTextChanged` (selection or value change) | N/A | N/A |
| Clear | Button | Action: clear search (no comment in the code) | ClearSearchCommand → `ConfigDescriptionTabViewModel.ClearSearch` | N/A | N/A |
| Only rows without a description | CheckBox | Switches `ShowUndescribedOnly` | `OnShowUndescribedOnlyChanged` (selection or value change) | N/A | N/A |
| Lock all | Button | Action: set (no comment in the code) | LockAllCommand → `DoorLockTabViewModel.SetAsync(Rows.ToList()` | `IDigitalIOService.WriteOutputAsync` | `GVL_Outputs.Outputs[i]` |
| Unlock all | Button | Action: set (no comment in the code) | UnlockAllCommand → `DoorLockTabViewModel.SetAsync(Rows.ToList()` | `IDigitalIOService.WriteOutputAsync` | `GVL_Outputs.Outputs[i]` |
| Rows | ItemsControl | Shows the list `Rows` | N/A (binding only) | N/A | N/A |
| Lock | Button | Action: set (no comment in the code) | LockCommand → `DoorLockTabViewModel.SetAsync(new[] { row }, false)` | `IDigitalIOService.WriteOutputAsync` | `GVL_Outputs.Outputs[i]` |
| Unlock | Button | Action: set (no comment in the code) | UnlockCommand → `DoorLockTabViewModel.SetAsync(new[] { row }, true)` | `IDigitalIOService.WriteOutputAsync` | `GVL_Outputs.Outputs[i]` |
| Terminal Name: | TextBox | Shows or edits `TerminalName` | N/A (binding only) | N/A | N/A |
| Serial Number: | TextBox | Shows or edits `SerialNumber` | N/A (binding only) | N/A | N/A |
| Reset | Button | "Clears the strings in the Terminal Name and Serial Number controls." | ResetCommand → `EarlyWarningTabViewModel.Reset` | N/A | N/A |
| Test | Button | Action: test (no comment in the code) | TestCommand → `EarlyWarningTabViewModel.TestAsync` | `IEarlyWarning.TestAsync` | N/A |
| Request body | TextBox | Shows or edits `RequestBody` | N/A (binding only) | N/A | N/A |
| Response body | TextBox | Shows or edits `ResponseBody` | N/A (binding only) | N/A | N/A |
| !!! Disable the early warning for common defect factors | CheckBox | The spec's tick box: ticked = disabled. | N/A (binding only) | N/A | N/A |
| Back | Button | Action: back (no comment in the code) | BackCommand → `MaintenanceTabViewModel.Back` | N/A | N/A |
| Add New Item | Button | A blank line for the fixture, with this machine's project and line filled in. | AddCommand → `MaintenanceTabViewModel.AddNewItem` | N/A | N/A |
| Remove | Button | Action: remove (no comment in the code) | RemoveCommand → `MaintenanceTabViewModel.RemoveAsync` | `IMaintenanceStore.Remove`, `IMesClient.GetCmdResultAsync` | N/A |
| Maint. / Add | Button | Action: maintain (no comment in the code) | MaintainCommand → `MaintenanceTabViewModel.MaintainAsync` | `IMaintenanceStore.Save`, `IMesClient.GetCmdResultAsync` | N/A |
| Cancel | Button | "Cancel the operation and leave the edit state": unsent lines are dropped. | CancelCommand → `MaintenanceTabViewModel.Cancel` | N/A | N/A |
| Export | Button | Action: export (no comment in the code) | ExportCommand → `MaintenanceTabViewModel.Export` | `ICsvExportService.Export` | N/A |
| Edit | Button | Action (no comment in the code) | EditCommand → `MaintenanceTabViewModel.(lambda)` | `ICsvExportService.Export`, `IMaintenanceStore.Save`, `IMesClient.GetCmdResultAsync`, `IMaintenanceStore.Remove` | N/A |
| Fixtures | ItemsControl | Shows the list `Fixtures` | N/A (binding only) | N/A | N/A |
| Open Fixture | Button | Action: open fixture (no comment in the code) | OpenFixtureCommand → `MaintenanceTabViewModel.OpenFixture` | N/A | N/A |
| IsSelected | CheckBox | The "Active" column: the one line the operator is working on. | N/A (binding only) | N/A | N/A |
| Maintenance | TextBox | Shows or edits `Project` | N/A (binding only) | N/A | N/A |
| Maintenance | TextBox | Shows or edits `Line` | N/A (binding only) | N/A | N/A |
| Maintenance | TextBox | Shows or edits `Item` | N/A (binding only) | N/A | N/A |
| Maintenance | TextBox | Shows or edits `PeriodText` | N/A (binding only) | N/A | N/A |
| Maintenance | TextBox | Shows or edits `ThresholdText` | N/A (binding only) | N/A | N/A |
| Maintenance Checker | ComboBox | Lets the user choose one of the items | `OnSelectedIntervalChanged` (selection or value change) | N/A | N/A |
| Load DFM Sample | Button | Action: load dfm sample (no comment in the code) | LoadDfmSampleCommand → `MaintenanceChecklistTabViewModel.LoadDfmSample` | `IMaintenanceChecklistService.HasActiveSubmission`, `IMaintenanceChecklistService.Validate` | N/A |
| Download Check List | Button | Action: download (no comment in the code) | DownloadCommand → `MaintenanceChecklistTabViewModel.DownloadAsync` | `IMaintenanceChecklistTransport.DownloadChecklistAsync`, `IMaintenanceChecklistService.PopulateAutoValuesAsync`, `IMaintenanceChecklistService.EvaluateDueIntervals`, `IMaintenanceChecklistService.ShouldSendHourlyReminder`, `IMaintenanceChecklistService.HasActiveSubmission` | N/A |
| Refresh Auto | Button | Action: refresh auto (no comment in the code) | RefreshAutoCommand → `MaintenanceChecklistTabViewModel.RefreshAutoAsync` | `IMaintenanceChecklistService.PopulateAutoValuesAsync`, `IMaintenanceChecklistService.EvaluateDueIntervals`, `IMaintenanceChecklistService.ShouldSendHourlyReminder`, `IMaintenanceChecklistService.HasActiveSubmission`, `IMaintenanceChecklistService.Validate` | N/A |
| Upload Check List | Button | Action: submit (no comment in the code) | SubmitCommand → `MaintenanceChecklistTabViewModel.SubmitAsync` | `IBadgePrompt.RequestBadge`, `IMaintenanceChecklistService.SubmitChecklistAsync`, `IMaintenanceChecklistService.EvaluateDueIntervals`, `IMaintenanceChecklistService.ShouldSendHourlyReminder` | N/A |
| Retry Pending | Button | Action: retry pending (no comment in the code) | RetryPendingCommand → `MaintenanceChecklistTabViewModel.RetryPendingAsync` | `IMaintenanceChecklistService.RetryPendingAsync`, `IMaintenanceChecklistService.EvaluateDueIntervals`, `IMaintenanceChecklistService.ShouldSendHourlyReminder`, `IMaintenanceChecklistService.HasActiveSubmission`, `IMaintenanceChecklistService.Validate` | N/A |
| Acknowledge Hour | Button | Action: dismiss reminder (no comment in the code) | DismissReminderCommand → `MaintenanceChecklistTabViewModel.DismissReminder` | `IMaintenanceChecklistStore.MarkReminderSent`, `IMaintenanceChecklistService.EvaluateDueIntervals`, `IMaintenanceChecklistService.ShouldSendHourlyReminder`, `IMaintenanceChecklistService.HasActiveSubmission`, `IMaintenanceChecklistService.Validate` | N/A |
| Item: | TextBox | Shows or edits `NewItemTitle` | N/A (binding only) | N/A | N/A |
| SourceKey: | TextBox | Shows or edits `NewItemSourceKey` | N/A (binding only) | N/A | N/A |
| Auto-Collect | CheckBox | Switches `NewItemAutoCollected` | N/A (binding only) | N/A | N/A |
| Add Item | Button | Action: add draft item (no comment in the code) | AddDraftItemCommand → `MaintenanceChecklistTabViewModel.AddDraftItem` | `IMaintenanceChecklistService.HasActiveSubmission`, `IMaintenanceChecklistService.Validate` | N/A |
| Remove Selected | Button | Action: remove selected (no comment in the code) | RemoveSelectedCommand → `MaintenanceChecklistTabViewModel.RemoveSelected` | `IMaintenanceChecklistService.HasActiveSubmission`, `IMaintenanceChecklistService.Validate` | N/A |
| Items | DataGrid | Shows the list `Items` | N/A (binding only) | N/A | N/A |
| OK | CheckBox | Switches `IsOkSelected` | N/A (binding only) | N/A | N/A |
| SourceKey: | TextBox | Shows or edits `Value` | N/A (binding only) | N/A | N/A |
| IsCompleted | CheckBox | Switches `IsCompleted` | N/A (binding only) | N/A | N/A |
| Submissions | DataGrid | Shows the list `Submissions` | N/A (binding only) | N/A | N/A |
| Cancel | Button | Action: load (no comment in the code) | RevertCommand → `RmsTabViewModel.Load` | N/A | N/A |
| Save | Button | Checks and saves the edited values | SaveCommand → `RmsTabViewModel.Save` | `IRmsSettingsStore.Save` | N/A |
| Enable RMS recipe download | CheckBox | Switches `IsEnabled` | `OnIsEnabledChanged` (selection or value change) | N/A | N/A |
| RMS address: | TextBox | Shows or edits `ServerUrl` | `OnServerUrlChanged` (selection or value change) | N/A | N/A |
| Station ID: | TextBox | What RMS knows this machine by; the SOP's StationID. | N/A (binding only) | N/A | N/A |
| Local firmware version: | TextBox | Shows or edits `LocalFirmwareVersion` | `OnLocalFirmwareVersionChanged` (selection or value change) | N/A | N/A |
| Recipe folder: | TextBox | Shows or edits `RecipeFolder` | `OnRecipeFolderChanged` (selection or value change) | N/A | N/A |
| Backup folder: | TextBox | Shows or edits `BackupFolder` | `OnBackupFolderChanged` (selection or value change) | N/A | N/A |
| When RMS cannot be reached, run with the local recipe (otherwise START is held until the connection is back) | CheckBox | Switches `RunWithoutRms` | `OnRunWithoutRmsChanged` (selection or value change) | N/A | N/A |
| Version: | TextBox | Shows or edits `InstalledVersion` | N/A (binding only) | N/A | N/A |
| Hash key: | TextBox | Shows or edits `InstalledHash` | N/A (binding only) | N/A | N/A |
| Last sync: | TextBox | Shows or edits `LastSync` | N/A (binding only) | N/A | N/A |
| Open log folder | Button | Action: open log (no comment in the code) | OpenLogCommand → `RmsTabViewModel.OpenLog` | `ILogFolderService.OpenFolder` | N/A |
| Sync now | Button | Action: sync (no comment in the code) | SyncCommand → `RmsTabViewModel.SyncAsync` | `IRmsSyncService.CheckAndSyncAsync` | N/A |

### 36.21 AudioVisionView

File: `Nova.Wpf.App/Views/Pages/Audio/AudioVisionView.xaml`. View model or class: `AudioVisionViewModel` (parts of the view bind to: `CcdTile`).

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| Tiles | ItemsControl | The newest images, newest first. | N/A (binding only) | N/A | N/A |
| Select Tile | Button | Action: select tile (no comment in the code) | SelectTileCommand → `AudioVisionViewModel.SelectTile` | N/A | N/A |
| SelectedTile.Information | ItemsControl | Shows the list `SelectedTile.Information` | N/A (binding only) | N/A | N/A |

### 36.22 CncTabView

File: `Nova.Wpf.App/Views/Pages/Audio/CncTabView.xaml`. View model or class: `CncTabViewModel` (parts of the view bind to: `CncAxisRow`, `CncMCodeRow`, `CncVeRow`). Live PLC source: `GVL_Channel_Interface.CNCData.CNC_Ch[n].PlcToUi`, `MAIN.cnccall.cnc[n].HMI_DISPLAY`.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| Locked on Pre- and Post-Inspection (one table for both channels), and while positions are being edited (Save or leave the tab first). | ComboBox | Lets the user choose one of the items | `OnSelectedChannelChanged` (selection or value change) | N/A | N/A |
| SelectedView | ListBox | Shows the list `SelectedView` | N/A (binding only) | N/A | N/A |
| The axis that Enable, Move, Jog and the cards below act on. Locked while a move runs. | ComboBox | Lets the user choose one of the items | N/A (binding only) | N/A | N/A |
| Channel.DeviceStatus | ItemsControl | Shows the list `Channel.DeviceStatus` | N/A (binding only) | N/A | N/A |
| Switches the selected axis on or off; the other axes stay as they are. Machine in Manual. Every axis has its own switch on the Axes view. | ToggleButton | The switch of one axis was clicked: the other axes stay as they are. | ToggleAxisEnableCommand → `CncChannelViewModel.ToggleAxisEnable` | `ICncChannelService.SetAxisEnabledAsync`, `ICncChannelService.ReadStatus` | `MAIN.cnccall.cncItf[n].HMI_CMD.bAXIS_ENABLE` / `bAXIS_DISABLE` |
| Auto, MDI, Jog or Reference: the request is pulsed and the PLC's active mode is shown. | ComboBox | Lets the user choose one of the items | N/A (binding only) | N/A | N/A |
| Resets the channel and the selected axis. An axis alarm (the red chip) needs the machine's RESET on the Log tab. | Button | The channel's Reset, then the selected axis's own. | ClearErrorCommand → `CncChannelViewModel.ClearError` | `ICncChannelService.ResetAsync`, `ICncChannelService.ClearAxisErrorAsync` | `…CNC_Ch[n].UiToPlc.bReset`, `MAIN.cnccall.cncItf[n].HMI_CMD.bCLEAR_ERROR` |
| MOTION CONTROL | TextBox | Shows or edits `Channel.MovePosition` | N/A (binding only) | N/A | N/A |
| MOTION CONTROL | TextBox | Shows or edits `Channel.MoveFeed` | N/A (binding only) | N/A | N/A |
| Acceleration | TextBox | Shows or edits `Channel.MoveAcceleration` | N/A (binding only) | N/A | N/A |
| Deceleration | TextBox | Shows or edits `Channel.MoveDeceleration` | N/A (binding only) | N/A | N/A |
| Machine in Manual, axis enabled and referenced: moves the selected axis to the target. | Button | Control view: the selected axis to the typed target. | MoveCommand → `CncChannelViewModel.Move` | `ICncChannelService.MoveAxisToAsync` | `MAIN.cnccall.cncItf[n].HMI_CMD.uABS_CMD.*` |
| Stops the axes of this channel and a running program (Cycle Stop) | Button | Stops the axes (a running move) and pulses Cycle Stop (a program on the channel): each is sent even if the other fails. | StopCommand → `CncChannelViewModel.Stop` | `ICncChannelService.StopAxesAsync`, `ICncChannelService.CycleStopAsync` | `MAIN.cnccall.cncItf[n].HMI_CMD.uHOME_CMD.bSTOP`, `…CNC_Ch[n].UiToPlc.bCycleStop` |
| FEED OVERRIDE | Slider | Shows `Channel.FeedOverride` | N/A (binding only) | N/A | N/A |
| Apply | Button | Action: apply feed override (no comment in the code) | ApplyFeedOverrideCommand → `CncChannelViewModel.ApplyFeedOverride` | `ICncChannelService.SetFeedOverrideAsync` | `…CNC_Ch[n].UiToPlc.nFeedOverride` |
| PROGRAM PATH (AUTO) | TextBox | Shows or edits `Channel.ProgramPath` | N/A (binding only) | N/A | N/A |
| Write | Button | Action: write program path (no comment in the code) | WriteProgramPathCommand → `CncChannelViewModel.WriteProgramPath` | `ICncChannelService.WriteProgramPathAsync` | `…CNC_Ch[n].UiToPlc.sProgramPath` |
| Rapid, user speed or inching | ComboBox | Lets the user choose one of the items | N/A (binding only) | N/A | N/A |
| JOG CONTROL | TextBox | Shows or edits `Channel.JogSpeed` | N/A (binding only) | N/A | N/A |
| Inching step | ComboBox | Lets the user choose one of the items | N/A (binding only) | N/A | N/A |
| Hold to jog the axis in the minus direction | Button | Moves while the button is held: jog minus | LostMouseCapture=Jog_Release, MouseLeave=Jog_Release, PreviewMouseDown=JogMinus_PreviewMouseDown, PreviewMouseUp=Jog_Release (code-behind) | N/A | N/A |
| Hold to jog the axis in the plus direction | Button | Moves while the button is held: jog plus | LostMouseCapture=Jog_Release, MouseLeave=Jog_Release, PreviewMouseDown=JogPlus_PreviewMouseDown, PreviewMouseUp=Jog_Release (code-behind) | N/A | N/A |
| AxesGrid | DataGrid | Shows the list `Channel.Axes` | N/A (binding only) | N/A | N/A |
| Switches this axis on or off; the others stay as they are. Machine in Manual. | ToggleButton | The switch of one axis was clicked: the other axes stay as they are. | ToggleAxisEnableCommand → `CncChannelViewModel.ToggleAxisEnable` | `ICncChannelService.SetAxisEnabledAsync`, `ICncChannelService.ReadStatus` | `MAIN.cnccall.cncItf[n].HMI_CMD.bAXIS_ENABLE` / `bAXIS_DISABLE` |
| Position / distance (mm) | TextBox | Shows or edits `MovePosition` | N/A (binding only) | N/A | N/A |
| Velocity (mm/s) | TextBox | Shows or edits `MoveVelocity` | N/A (binding only) | N/A | N/A |
| Acceleration | TextBox | Shows or edits `MoveAcceleration` | N/A (binding only) | N/A | N/A |
| Deceleration | TextBox | Shows or edits `MoveDeceleration` | N/A (binding only) | N/A | N/A |
| Move absolute | Button | Action: move absolute (no comment in the code) | MoveAbsoluteCommand → `CncChannelViewModel.MoveAbsolute` | `ICncChannelService.MoveAxisToAsync` | `MAIN.cnccall.cncItf[n].HMI_CMD.uABS_CMD.*` |
| Move relative | Button | Action: move relative (no comment in the code) | MoveRelativeCommand → `CncChannelViewModel.MoveRelative` | `ICncChannelService.MoveAxisToAsync` | `MAIN.cnccall.cncItf[n].HMI_CMD.uABS_CMD.*` |
| Stop | Button | Stops the axes (a running move) and pulses Cycle Stop (a program on the channel): each is sent even if the other fails. | StopCommand → `CncChannelViewModel.Stop` | `ICncChannelService.StopAxesAsync`, `ICncChannelService.CycleStopAsync` | `MAIN.cnccall.cncItf[n].HMI_CMD.uHOME_CMD.bSTOP`, `…CNC_Ch[n].UiToPlc.bCycleStop` |
| Set reference | Button | Action: set reference (no comment in the code) | SetReferenceCommand → `CncChannelViewModel.SetReference` | `ICncChannelService.SetReferenceAsync` | `…CNC_Ch[n].UiToPlc.stAxisCmd[a].bSetReference` / `bClearReference` |
| Clear reference | Button | Action: clear reference (no comment in the code) | ClearReferenceCommand → `CncChannelViewModel.ClearReference` | `ICncChannelService.SetReferenceAsync` | `…CNC_Ch[n].UiToPlc.stAxisCmd[a].bSetReference` / `bClearReference` |
| Channel.MCodes | ItemsControl | Shows the list `Channel.MCodes` | N/A (binding only) | N/A | N/A |
| Ack | Button | Action: acknowledge mcode (no comment in the code) | AcknowledgeMCodeCommand → `CncChannelViewModel.AcknowledgeMCode` | `ICncChannelService.AcknowledgeMCodeAsync` | `…CNC_Ch[n].UiToPlc.MCodeAck[i]` |
| Channel.VeVariables | DataGrid | Shows the list `Channel.VeVariables` | N/A (binding only) | N/A | N/A |
| Value is what the PLC reports (PlcToUi.stVEVar). Write sends New value to UiToPlc.stVEVar. | TextBox | Shows or edits `NewValue` | N/A (binding only) | N/A | N/A |
| Write | Button | Action: write ve (no comment in the code) | WriteVeCommand → `CncChannelViewModel.WriteVe` | `ICncChannelService.WriteVeVariableAsync` | `…CNC_Ch[n].UiToPlc.stVEVar[i]` |

### 36.23 LogTabView

File: `Nova.Wpf.App/Views/Pages/Audio/LogTabView.xaml`. View model or class: `LogTabViewModel`. Live PLC source: `GVL_Alarm.fbAlarmManager.aAlarms`, `MAIN.seqlog.aLog[n]`.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| Home Machine | Button | Action (no comment in the code) | HomeMachineCommand → `ManualTabViewModel.HomeMachine` | `IMachineOrchestrator.StartHomingAsync` | Commands.HomingStart (blank in the map) |
| Reset Machine | Button | Action (no comment in the code) | ResetMachineCommand → `ManualTabViewModel.ResetMachine` | `IMachineOrchestrator.ResetAlarms` | `MAIN.bResetPb` (pulse) |
| RunningLog.Logs | ItemsControl | Shows the list `RunningLog.Logs` | N/A (binding only) | N/A | N/A |
| ActiveAlarms | ItemsControl | Shows the list `ActiveAlarms` | N/A (binding only) | N/A | N/A |

### 36.24 CalibrationDeviceView

File: `Nova.Wpf.App/Views/Pages/Calibration/CalibrationDeviceView.xaml`. View model or class: `CalibrationDeviceViewModel`.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| Devices | ItemsControl | Shows the list `Devices` | N/A (binding only) | N/A | N/A |

### 36.25 CalibrationView

File: `Nova.Wpf.App/Views/Pages/Calibration/CalibrationView.xaml`. View model or class: `CalibrationViewModel`.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| Manual mode | CheckBox | True while this section holds the machine in manual mode. | N/A (binding only) | N/A | N/A |
| SelectedTab | TabControl | Shows `SelectedTab` | `OnSelectedTabChanged` (selection or value change) | N/A | N/A |

### 36.26 AxisControlView

File: `Nova.Wpf.App/Views/Pages/Manual/AxisControlView.xaml`. View model or class: `AxisControlViewModel`. Live PLC source: `MAIN.servocall.servo[Id].HMI_DISPLAY` (selected axis).

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| Locked while the selected axis is moving: one axis at a time. | ComboBox | Lets the user choose one of the items | `OnSelectedAxisChanged` (selection or value change) | N/A | N/A |
| AxisParameters | ItemsControl | Configured parameters of the selected axis, shown read-only beside the controls. | N/A (binding only) | N/A | N/A |
| DeviceStatus | ItemsControl | Shows the list `DeviceStatus` | N/A (binding only) | N/A | N/A |
| IsEnabled | ToggleButton | Switches `IsEnabled` | `OnIsEnabledChanged` (selection or value change) | N/A | N/A |
| Clear error | Button | Action: clear error (no comment in the code) | ClearErrorCommand → `AxisControlViewModel.ClearError` | `IAxis` | `MAIN.servocall.servoItf[Id].HMI_CMD.bCLEAR_ERROR` |
| MOTION CONTROL | TextBox | Shows or edits `Position` | N/A (binding only) | N/A | N/A |
| MOTION CONTROL | TextBox | Shows or edits `Speed` | N/A (binding only) | N/A | N/A |
| Start | Button | Action: move (no comment in the code) | MoveCommand → `AxisControlViewModel.Move` | `IAxis.MoveAbsoluteAsync` | `MAIN.servocall.servoItf[Id].HMI_CMD.uABS_CMD.bABS_MOVE_CMD` |
| Stop | Button | Action: stop (no comment in the code) | StopCommand → `AxisControlViewModel.Stop` | `IAxis` | `MAIN.servocall.servoItf[Id].HMI_CMD.uHOME_CMD.bSTOP` |
| HOMING CONTROL | TextBox | Shows or edits `HomeVelocity` | N/A (binding only) | N/A | N/A |
| Home | Button | Action: home (no comment in the code) | HomeCommand → `AxisControlViewModel.Home` | `IAxis` | `MAIN.servocall.servoItf[Id].HMI_CMD.uHOME_CMD.bHOME_CMD` |
| Stop | Button | Action: home stop (no comment in the code) | HomeStopCommand → `AxisControlViewModel.HomeStop` | `IAxis` | `MAIN.servocall.servoItf[Id].HMI_CMD.uHOME_CMD.bSTOP` |
| JOG CONTROL | TextBox | Shows or edits `JogSpeed` | N/A (binding only) | N/A | N/A |
| Jog | Button | Moves while the button is held: jog reverse | MouseLeave=Jog_MouseLeave, PreviewMouseDown=JogReverse_PreviewMouseDown, PreviewMouseUp=Jog_PreviewMouseUp (code-behind) | N/A | N/A |
| Jog | Button | Moves while the button is held: jog forward | MouseLeave=Jog_MouseLeave, PreviewMouseDown=JogForward_PreviewMouseDown, PreviewMouseUp=Jog_PreviewMouseUp (code-behind) | N/A | N/A |
| POINT TO POINT CONTROL | TextBox | Shows or edits `StartPosition` | N/A (binding only) | N/A | N/A |
| POINT TO POINT CONTROL | TextBox | Shows or edits `PointToPointSpeed` | N/A (binding only) | N/A | N/A |
| POINT TO POINT CONTROL | TextBox | Shows or edits `Iterations` | N/A (binding only) | N/A | N/A |
| POINT TO POINT CONTROL | TextBox | Shows or edits `EndPosition` | N/A (binding only) | N/A | N/A |
| POINT TO POINT CONTROL | TextBox | Shows or edits `Wait` | N/A (binding only) | N/A | N/A |
| Start | Button | Action: point to point move (no comment in the code) | PointToPointMoveCommand → `AxisControlViewModel.PointToPointMove` | `IAxis` | `MAIN.servocall.servoItf[Id].HMI_CMD.uABS_CMD.*` |
| Stop | Button | Action: point to point stop (no comment in the code) | PointToPointStopCommand → `AxisControlViewModel.PointToPointStop` | `IAxis` | `MAIN.servocall.servoItf[Id].HMI_CMD.uHOME_CMD.bSTOP` |
| CONTINUOUS MOTION | TextBox | Shows or edits `ContinuousSpeed` | N/A (binding only) | N/A | N/A |
| Continuous reverse | Button | Action: continuous reverse (no comment in the code) | ContinuousReverseCommand → `AxisControlViewModel.ContinuousReverse` | `IAxis` | `MAIN.servocall.servoItf[Id].HMI_CMD.uJOG_CMD.bSERVO_JOB_BAC` |
| Stop continuous motion | Button | Action: continuous stop (no comment in the code) | ContinuousStopCommand → `AxisControlViewModel.ContinuousStop` | `IAxis` | `MAIN.servocall.servoItf[Id].HMI_CMD.uHOME_CMD.bSTOP` |
| Continuous forward | Button | Action: continuous forward (no comment in the code) | ContinuousForwardCommand → `AxisControlViewModel.ContinuousForward` | `IAxis` | `MAIN.servocall.servoItf[Id].HMI_CMD.uJOG_CMD.bSERVO_JOG_FOR` |

### 36.27 CameraControlView

File: `Nova.Wpf.App/Views/Pages/Manual/CameraControlView.xaml`. View model or class: `CameraControlViewModel`. Live PLC source: `MAIN.visioncall.VisionData[Id].status`.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| RepeatButton | RepeatButton | Shows a state set by a style or trigger | N/A (binding only) | N/A | N/A |
| Select CCD | ComboBox | Lets the user choose one of the items | `OnSelectedDeviceChanged` (selection or value change) | N/A | N/A |
| SEND COMMAND | TextBox | Shows or edits `SendCommand` | `OnSendCommandChanged` (selection or value change) | N/A | N/A |
| Refresh | Button | Action: refresh response (no comment in the code) | RefreshResponseCommand → `CameraControlViewModel.RefreshResponse` | N/A | N/A |
| Console | ItemsControl | The selected CCD's own Received Response history (FAM 2 Bug_Id_038 / MS_16). | N/A (binding only) | N/A | N/A |
| CONNECT DEVICE | Button | Action: connect device (no comment in the code) | ConnectDeviceCommand → `CameraControlViewModel.ConnectDevice` | `ICommDevice` | `MAIN.visioncall.VisionData[Id].hmicmd.connect` |
| TRIGGER CAPTURE | Button | Action: trigger capture (no comment in the code) | TriggerCaptureCommand → `CameraControlViewModel.TriggerCapture` | `ICommDevice` | `MAIN.visioncall.VisionData[Id].hmicmd.trigger` / `trigger_cmd` |
| DISCONNECT | Button | Action: disconnect (no comment in the code) | DisconnectCommand → `CameraControlViewModel.Disconnect` | `ICommDevice` | `MAIN.visioncall.VisionData[Id].hmicmd.disconnect` |

### 36.28 ConsoleDeviceView

File: `Nova.Wpf.App/Views/Pages/Manual/ConsoleDeviceView.xaml`. View model or class: `ConsoleDeviceViewModel`. Live PLC source: `MAIN.scannercall.ScannerData[Id].status` (Scanner); SFC has no driver.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| RepeatButton | RepeatButton | Shows a state set by a style or trigger | N/A (binding only) | N/A | N/A |
| >> | ComboBox | Lets the user choose one of the items | `OnSelectedDeviceChanged` (selection or value change) | N/A | N/A |
| STATUS | TextBox | Shows or edits `SendCommand` | N/A (binding only) | N/A | N/A |
| Refresh | Button | Action: refresh response (no comment in the code) | RefreshResponseCommand → `ConsoleDeviceViewModel.RefreshResponse` | N/A | N/A |
| Console | ItemsControl | The selected device's own Received Response history. | N/A (binding only) | N/A | N/A |
| CONNECT DEVICE | Button | Action: connect device (no comment in the code) | ConnectDeviceCommand → `ConsoleDeviceViewModel.ConnectDevice` | `ICommDevice` | `MAIN.scannercall.ScannerData[Id].hmicmd.connect` (Scanner) |
| Trigger | Button | Action: trigger (no comment in the code) | TriggerCommand → `ConsoleDeviceViewModel.Trigger` | `ICommDevice` | `MAIN.scannercall.ScannerData[Id].hmicmd.trigger` (Scanner) |
| DISCONNECT | Button | Action: disconnect (no comment in the code) | DisconnectCommand → `ConsoleDeviceViewModel.Disconnect` | `ICommDevice` | `MAIN.scannercall.ScannerData[Id].hmicmd.disconnect` (Scanner) |

### 36.29 CylinderControlView

File: `Nova.Wpf.App/Views/Pages/Manual/CylinderControlView.xaml`. View model or class: `CylinderControlViewModel`. Live PLC source: `MAIN.cylindercall.CylinderData[Id].in` (every cylinder).

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| Extend | Button | Action (no comment in the code) | ExtendCommand → `CylinderItemViewModel.Extend` | `ICylinder` | `MAIN.cylindercall.CylinderData[Id].hmicmd.work` |
| WorkSensors | ItemsControl | Shows the list `WorkSensors` | N/A (binding only) | N/A | N/A |
| Retract | Button | Action (no comment in the code) | RetractCommand → `CylinderItemViewModel.Retract` | `ICylinder` | `MAIN.cylindercall.CylinderData[Id].hmicmd.home` |
| HomeSensors | ItemsControl | Shows the list `HomeSensors` | N/A (binding only) | N/A | N/A |
| Cylinders | ItemsControl | Shows the list `Cylinders` | N/A (binding only) | N/A | N/A |

### 36.30 ManualView

File: `Nova.Wpf.App/Views/Pages/Manual/ManualView.xaml`. View model or class: `ManualViewModel`.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| SelectedTab | TabControl | Shows `SelectedTab` | `OnSelectedTabChanged` (selection or value change) | N/A | N/A |

### 36.31 PlcDevicePanelView

File: `Nova.Wpf.App/Views/Pages/Manual/PlcDevicePanelView.xaml`. View model or class: `PlcDevicePanelViewModel` (parts of the view bind to: `DeviceSwitch`, `DeviceCommand`, `DeviceSettingGroup`). Live PLC source: the device block of `ThirdPartyDevices` in the symbol map.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| Items | ItemsControl | Shows the list `Items` | N/A (binding only) | N/A | N/A |
| In use | TextBox | Shows or edits `Text` | N/A (binding only) | N/A | N/A |
| Sets every value in this card to 0 in the PLC | Button | Sets every value of the card to 0 in the PLC (written and read back like any other write) and empties the entry boxes and their error marks. | ClearCommand → `PlcDevicePanelViewModel.ClearGroupAsync(group)` | `IPlcDeviceService` | the group's setting members, see 35 |
| (Send icon) | Button | Sends the device function of this button, see table 36.0 | ApplyCommand → `PlcDevicePanelViewModel.ApplyAsync(group)` | `IPlcDeviceService` | the group's setting members, see 35 |
| Reset | ComboBox | Lets the user choose one of the items | N/A (binding only) | N/A | N/A |
| Indicators | ItemsControl | Shows the list `Indicators` | N/A (binding only) | N/A | N/A |
| Switches | ItemsControl | Shows the list `Switches` | N/A (binding only) | N/A | N/A |
| Toggle | ToggleButton | What the PLC reports the switch as; null until it does. | ToggleCommand → `PlcDevicePanelViewModel.{ bool on = toggle.IsOn != true; return SendAsync(label +...` | `IPlcDeviceService` | see table 36.0 below |
| Commands | ItemsControl | Shows the list `Commands` | N/A (binding only) | N/A | N/A |
| Btn | Button | Sends the device function of this button, see table 36.0 | Command → `PlcDevicePanelViewModel.{ if (!IsRequirementMet(label, requiredKey, requiredText)...` | `IPlcDeviceService` | see table 36.0 below |
| PlainSettingGroups | ItemsControl | The settings cards without notes: in the left column, under the buttons. | N/A (binding only) | N/A | N/A |
| LeftReadingGroups | ItemsControl | The reading cards of the left column and of the right column (all of them are in ReadingGroups). | N/A (binding only) | N/A | N/A |
| RightReadingGroups | ItemsControl | Shows the list `RightReadingGroups` | N/A (binding only) | N/A | N/A |
| NotedSettingGroups | ItemsControl | The settings cards with notes: in a row of their own, with the notes card to their right. | N/A (binding only) | N/A | N/A |
| Notes | ItemsControl | The notes shown in a card of their own to the right of this one: the card's general notes, then one per input. | N/A (binding only) | N/A | N/A |

### 36.32 RobotControlView

File: `Nova.Wpf.App/Views/Pages/Manual/RobotControlView.xaml`. View model or class: `RobotControlViewModel`. Live PLC source: `Robot{Id}_hw_IO_GVL.hwInputs` / `.hwOutputs`, read every 200 ms.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| StatusIndicator | StatusIndicator | Shows a state set by a style or trigger | N/A (binding only) | N/A | N/A |
| Toggle Output | ToggleButton | Switches a Bool output; the next read shows what the PLC made of it. | ToggleOutputCommand → `RobotControlViewModel.ToggleOutput` | `IRobotIOService.WriteOutputAsync` | `Robot{Id}_hw_IO_GVL.hwOutputs.*` |
| Select Robot Unit | ComboBox | Lets the user choose one of the items | `OnSelectedRobotChanged` (selection or value change) | N/A | N/A |
| DigitalInputs | ItemsControl | The Bool inputs. | N/A (binding only) | N/A | N/A |
| InputValues | ItemsControl | The Byte and Word inputs. | N/A (binding only) | N/A | N/A |
| DigitalOutputs | ItemsControl | The Bool outputs, which can be switched. | N/A (binding only) | N/A | N/A |
| OutputValues | ItemsControl | The Byte and Word outputs. | N/A (binding only) | N/A | N/A |

### 36.33 StepperControlView

File: `Nova.Wpf.App/Views/Pages/Manual/StepperControlView.xaml`. View model or class: `StepperControlViewModel` (parts of the view bind to: `AxisStatusItem`). Live PLC source: `MAIN.steppercall.stepperdata[Id].status` (selected stepper).

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| Stepper : | ComboBox | Lets the user choose one of the items | `OnSelectedMotorChanged` (selection or value change) | N/A | N/A |
| IsEnabled | ToggleButton | Switches `IsEnabled` | `OnIsEnabledChanged` (selection or value change) | N/A | N/A |
| Velocity | TextBox | Shows or edits `Speed` | N/A (binding only) | N/A | N/A |
| Reverse | Button | Action: reverse (no comment in the code) | ReverseCommand → `StepperControlViewModel.Reverse` | `IStepper` | `MAIN.steppercall.stepperdata[Id].hmicmd.brev` |
| Stop | Button | Action: stop (no comment in the code) | StopCommand → `StepperControlViewModel.Stop` | `IStepper` | `MAIN.steppercall.stepperdata[Id].hmicmd.bstop` |
| Forward | Button | Action: forward (no comment in the code) | ForwardCommand → `StepperControlViewModel.Forward` | `IStepper` | `MAIN.steppercall.stepperdata[Id].hmicmd.bfwd` |
| DeviceStatus | ItemsControl | Shows the list `DeviceStatus` | N/A (binding only) | N/A | N/A |
| StatusIndicator | StatusIndicator | Shows a state set by a style or trigger | N/A (binding only) | N/A | N/A |

### 36.34 VacuumControlView

File: `Nova.Wpf.App/Views/Pages/Manual/VacuumControlView.xaml`. View model or class: `VacuumControlViewModel`. Live PLC source: `MAIN.vaccumcall.vacuumdata[Id]` (selected unit).

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| Select Vacuum Unit | ComboBox | Lets the user choose one of the items | `OnSelectedUnitChanged` (selection or value change) | N/A | N/A |
| Vacuum | Button | Action (no comment in the code) | SetVacuumCommand → `VacuumUnitViewModel.SetVacuum` | `IVacuum` | `MAIN.vaccumcall.vacuumdata[Id].hmicmd.vacuum` |
| Off | Button | Action (no comment in the code) | SetOffCommand → `VacuumUnitViewModel.SetOff` | `IVacuum` | `MAIN.vaccumcall.vacuumdata[Id].hmicmd.*` (the PLC has no off command) |
| Blow | Button | Action (no comment in the code) | SetBlowCommand → `VacuumUnitViewModel.SetBlow` | `IVacuum` | `MAIN.vaccumcall.vacuumdata[Id].hmicmd.blow` |

### 36.35 CNCRecipeView

File: `Nova.Wpf.App/Views/Pages/Recipe/CNCRecipeView.xaml`. View model or class: `CNCRecipeViewModel` (parts of the view bind to: `CncLiveGroup`). Live PLC source: the CNC axes' ACS positions.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| JOG SPEED | TextBox | Jog speed, mm/s for the linear axes and deg/s for B, C; refused above the axis parameter speed. | N/A (binding only) | N/A | N/A |
| X2- | Button | Moves while the button is held: jog negative | LostMouseCapture=Jog_MouseLeave, MouseLeave=Jog_MouseLeave, PreviewMouseDown=JogNegative_PreviewMouseDown, PreviewMouseUp=Jog_PreviewMouseUp (code-behind) | N/A | N/A |
| X2+ | Button | Moves while the button is held: jog positive | LostMouseCapture=Jog_MouseLeave, MouseLeave=Jog_MouseLeave, PreviewMouseDown=JogPositive_PreviewMouseDown, PreviewMouseUp=Jog_PreviewMouseUp (code-behind) | N/A | N/A |
| Z2- | Button | Moves while the button is held: jog negative | LostMouseCapture=Jog_MouseLeave, MouseLeave=Jog_MouseLeave, PreviewMouseDown=JogNegative_PreviewMouseDown, PreviewMouseUp=Jog_PreviewMouseUp (code-behind) | N/A | N/A |
| Z2+ | Button | Moves while the button is held: jog positive | LostMouseCapture=Jog_MouseLeave, MouseLeave=Jog_MouseLeave, PreviewMouseDown=JogPositive_PreviewMouseDown, PreviewMouseUp=Jog_PreviewMouseUp (code-behind) | N/A | N/A |
| (RotateCcw icon) | Button | Moves while the button is held: jog negative | LostMouseCapture=Jog_MouseLeave, MouseLeave=Jog_MouseLeave, PreviewMouseDown=JogNegative_PreviewMouseDown, PreviewMouseUp=Jog_PreviewMouseUp (code-behind) | N/A | N/A |
| (RotateCw icon) | Button | Moves while the button is held: jog positive | LostMouseCapture=Jog_MouseLeave, MouseLeave=Jog_MouseLeave, PreviewMouseDown=JogPositive_PreviewMouseDown, PreviewMouseUp=Jog_PreviewMouseUp (code-behind) | N/A | N/A |
| Z1+ | Button | Moves while the button is held: jog positive | LostMouseCapture=Jog_MouseLeave, MouseLeave=Jog_MouseLeave, PreviewMouseDown=JogPositive_PreviewMouseDown, PreviewMouseUp=Jog_PreviewMouseUp (code-behind) | N/A | N/A |
| Z1- | Button | Moves while the button is held: jog negative | LostMouseCapture=Jog_MouseLeave, MouseLeave=Jog_MouseLeave, PreviewMouseDown=JogNegative_PreviewMouseDown, PreviewMouseUp=Jog_PreviewMouseUp (code-behind) | N/A | N/A |
| X1+ | Button | Moves while the button is held: jog positive | LostMouseCapture=Jog_MouseLeave, MouseLeave=Jog_MouseLeave, PreviewMouseDown=JogPositive_PreviewMouseDown, PreviewMouseUp=Jog_PreviewMouseUp (code-behind) | N/A | N/A |
| X1- | Button | Moves while the button is held: jog negative | LostMouseCapture=Jog_MouseLeave, MouseLeave=Jog_MouseLeave, PreviewMouseDown=JogNegative_PreviewMouseDown, PreviewMouseUp=Jog_PreviewMouseUp (code-behind) | N/A | N/A |
| Y1+ | Button | Moves while the button is held: jog positive | LostMouseCapture=Jog_MouseLeave, MouseLeave=Jog_MouseLeave, PreviewMouseDown=JogPositive_PreviewMouseDown, PreviewMouseUp=Jog_PreviewMouseUp (code-behind) | N/A | N/A |
| Y1- | Button | Moves while the button is held: jog negative | LostMouseCapture=Jog_MouseLeave, MouseLeave=Jog_MouseLeave, PreviewMouseDown=JogNegative_PreviewMouseDown, PreviewMouseUp=Jog_PreviewMouseUp (code-behind) | N/A | N/A |
| LiveGroups | ItemsControl | The live position tiles under their headings; replaced whole on reload. | N/A (binding only) | N/A | N/A |
| Axes | ItemsControl | Shows the list `Axes` | N/A (binding only) | N/A | N/A |
| ShownAxes | ItemsControl | The axes of this view's recipe table: what it shows there, teaches and saves. | N/A (binding only) | N/A | N/A |
| RecipeGrid | DataGrid | Shows the list `SelectedRow` | N/A (binding only) | N/A | N/A |
| CNC HMI | Button | Starts Beckhoff's CNC HMI, or brings it forward when it is already running. | OpenCncHmiCommand → `CNCRecipeViewModel.OpenCncHmi` | `ICncHmiLauncher.Launch` | N/A |
| Copy the live positions of the mapped axes into the recipe - Save keeps them | Button | Copies the live position of every mapped axis into the selected row; unmapped axes keep their value. | TeachCommand → `CNCRecipeViewModel.Teach` | N/A | N/A |
| Edit | Button | Starts editing | EditCommand → `CNCRecipeViewModel.Edit` | N/A | N/A |
| Save | Button | Checks and saves the edited values | SaveCommand → `CNCRecipeViewModel.Save` | `IRecipeService.SaveCncRecipe`, `IRecipeService.SaveCncInspectionRecipe`, `IPlcRecipeService.WriteCncRecipeAsync`, `IPlcRecipeService.WriteCncInspectionRecipeAsync` | `MAIN.recipe.Recipe[4]` / `[5]`, `MAIN.recipe.Recipe[6]` / `[7]` |

### 36.36 GantryRecipeView

File: `Nova.Wpf.App/Views/Pages/Recipe/GantryRecipeView.xaml`. View model or class: `GantryRecipeViewModel`. Live PLC source: `MAIN.servocall.servo[Id].HMI_DISPLAY`.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| SELECT GANTRY MODULE | ComboBox | Lets the user choose one of the items | `OnSelectedGantryModuleChanged` (selection or value change) | N/A | N/A |
| Edit | Button | Starts editing | EditCommand → `GantryRecipeViewModel.Edit` | N/A | N/A |
| Save | Button | Checks and saves the edited values | SaveCommand → `GantryRecipeViewModel.Save` | `IRecipeService.SaveGantryRecipeDynamic`, `IPlcRecipeService.WriteGantryRecipeAsync` | `MAIN.recipe.Recipe[gantry]` |
| AxisHeader | ItemsControl | The servo of each group of four columns, in table order: the header's first row. | N/A (binding only) | N/A | N/A |
| RecipeGrid | DataGrid | Shows the list `SelectedRow` | N/A (binding only) | N/A | N/A |
| Move | MenuItem | Action: move selected row (no comment in the code) | MoveSelectedRowCommand → `GantryRecipeViewModel.MoveSelectedRow` | `IAxis` | `MAIN.servocall.servoItf[Id].HMI_CMD.uABS_CMD.*` |
| Teach | MenuItem | Action: teach selected row (no comment in the code) | TeachSelectedRowCommand → `GantryRecipeViewModel.TeachSelectedRow` | IAxisMonitorService (live position) | `MAIN.servocall.servo[Id].HMI_DISPLAY` (read) |
| SELECT AXIS | ComboBox | Lets the user choose one of the items | `OnSelectedAxisChanged` (selection or value change) | N/A | N/A |
| MODE | ComboBox | Lets the user choose one of the items | N/A (binding only) | N/A | N/A |
| SPEED (MM/S) | TextBox | Shows or edits `Speed` | N/A (binding only) | N/A | N/A |
| POSITION (MM) | TextBox | Shows or edits `TargetPosition` | N/A (binding only) | N/A | N/A |
| Move | Button | Action: move (no comment in the code) | MoveCommand → `GantryRecipeViewModel.Move` | `IAxis` | `MAIN.servocall.servoItf[Id].HMI_CMD.uABS_CMD.*` |
| Stop | Button | Action: stop (no comment in the code) | StopCommand → `GantryRecipeViewModel.Stop` | `IAxis` | `MAIN.servocall.servoItf[Id].HMI_CMD.uHOME_CMD.bSTOP` |
| (ChevronUp icon) | Button | Moves while the button is held: jog positive | MouseLeave=Jog_MouseLeave, PreviewMouseDown=JogZPositive_PreviewMouseDown, PreviewMouseUp=Jog_PreviewMouseUp (code-behind) | N/A | N/A |
| (ChevronDown icon) | Button | Moves while the button is held: jog negative | MouseLeave=Jog_MouseLeave, PreviewMouseDown=JogZNegative_PreviewMouseDown, PreviewMouseUp=Jog_PreviewMouseUp (code-behind) | N/A | N/A |
| (RotateCcw icon) | Button | Moves while the button is held: jog rotate ccw | MouseLeave=Jog_MouseLeave, PreviewMouseDown=JogRotateCcw_PreviewMouseDown, PreviewMouseUp=Jog_PreviewMouseUp (code-behind) | N/A | N/A |
| (RotateCw icon) | Button | Moves while the button is held: jog rotate cw | MouseLeave=Jog_MouseLeave, PreviewMouseDown=JogRotateCw_PreviewMouseDown, PreviewMouseUp=Jog_PreviewMouseUp (code-behind) | N/A | N/A |
| (ChevronUp icon) | Button | Moves while the button is held: jog positive | MouseLeave=Jog_MouseLeave, PreviewMouseDown=JogYPositive_PreviewMouseDown, PreviewMouseUp=Jog_PreviewMouseUp (code-behind) | N/A | N/A |
| (ChevronLeft icon) | Button | Moves while the button is held: jog negative | MouseLeave=Jog_MouseLeave, PreviewMouseDown=JogXNegative_PreviewMouseDown, PreviewMouseUp=Jog_PreviewMouseUp (code-behind) | N/A | N/A |
| (ChevronRight icon) | Button | Moves while the button is held: jog positive | MouseLeave=Jog_MouseLeave, PreviewMouseDown=JogXPositive_PreviewMouseDown, PreviewMouseUp=Jog_PreviewMouseUp (code-behind) | N/A | N/A |
| (ChevronDown icon) | Button | Moves while the button is held: jog negative | MouseLeave=Jog_MouseLeave, PreviewMouseDown=JogYNegative_PreviewMouseDown, PreviewMouseUp=Jog_PreviewMouseUp (code-behind) | N/A | N/A |
| LoadCells | ItemsControl | Shows the list `LoadCells` | N/A (binding only) | N/A | N/A |

### 36.37 RecipeView

File: `Nova.Wpf.App/Views/Pages/Recipe/RecipeView.xaml`. View model or class: `RecipeViewModel`.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| SelectedTab | TabControl | Shows `SelectedTab` | `OnSelectedTabChanged` (selection or value change) | N/A | N/A |

### 36.38 RobotRecipeView

File: `Nova.Wpf.App/Views/Pages/Recipe/RobotRecipeView.xaml`. View model or class: `RobotRecipeViewModel`.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| Edit | Button | Starts editing | EditCommand → `RobotRecipeViewModel.Edit` | N/A | N/A |
| Save | Button | Checks and saves the edited values | SaveCommand → `RobotRecipeViewModel.Save` | `IRecipeService.SaveRobotRecipeDynamic`, `IPlcRecipeService.WriteRobotRecipeAsync` | Recipe.Robot (blank in the map) |
| SelectedRow | DataGrid | Shows the list `SelectedRow` | N/A (binding only) | N/A | N/A |

### 36.39 AeLimitsView

File: `Nova.Wpf.App/Views/Pages/Settings/AeLimitsView.xaml`. View model or class: `AeLimitsViewModel`.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| SearchText | TextBox | Shows or edits `SearchText` | `OnSearchTextChanged` (selection or value change) | N/A | N/A |
| Clear | Button | Action: clear search (no comment in the code) | ClearSearchCommand → `AeLimitsViewModel.ClearSearch` | N/A | N/A |
| Filter | Button | Shows or hides the filter row. | FilterCommand → `AeLimitsViewModel.Filter` | N/A | N/A |
| Export | Button | Writes what is on screen to CSV — search and filter included, so the export matches the table the operator is looking at. | ExportCommand → `AeLimitsViewModel.Export` | `ICsvExportService.Export` | N/A |
| Edit | Button | Starts editing | EditCommand → `AeLimitsViewModel.Edit` | N/A | N/A |
| Save | Button | Checks and saves the edited values | SaveCommand → `AeLimitsViewModel.Save` | `IMachineSettingsService.SaveAeLimitsDynamic` | N/A |
| Save | ComboBox | Limits the filter to one column; empty means every column. | `OnFilterColumnChanged` (selection or value change) | N/A | N/A |
| Save | TextBox | Shows or edits `FilterText` | `OnFilterTextChanged` (selection or value change) | N/A | N/A |
| Clear filter | Button | Action: clear filter (no comment in the code) | ClearFilterCommand → `AeLimitsViewModel.ClearFilter` | N/A | N/A |
| Rows | DataGrid | Shows the list `Rows` | N/A (binding only) | N/A | N/A |

### 36.40 AxisConfigurationTableView

File: `Nova.Wpf.App/Views/Pages/Settings/AxisConfigurationTableView.xaml`. View model or class: `AxisConfigurationTableViewModel`.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| Edit | Button | Starts editing | EditCommand → `AxisConfigurationTableViewModel.Edit` | `IMachineSettingsService.LoadAxisParametersDynamic` | N/A |
| Save | Button | Checks and saves the edited values | SaveCommand → `AxisConfigurationTableViewModel.Save` | `IMachineSettingsService.SaveAxisParametersDynamic` | N/A |
| Rows | DataGrid | Shows the list `Rows` | N/A (binding only) | N/A | N/A |

### 36.41 AxisParametersView

File: `Nova.Wpf.App/Views/Pages/Settings/AxisParametersView.xaml`. View model or class: `AxisConfigurationViewModel`.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| SelectedTab | TabControl | Shows `SelectedTab` | `OnSelectedTabChanged` (selection or value change) | N/A | N/A |

### 36.42 ConnectionGridView

File: `Nova.Wpf.App/Views/Pages/Settings/ConnectionGridView.xaml`. View model or class: `ConnectionGridViewModel`.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| Edit | Button | Starts editing | EditCommand → `ConnectionGridViewModel.Edit` | N/A | N/A |
| Save | Button | Checks and saves the edited values | SaveCommand → `ConnectionGridViewModel.Save` | `IMachineSettingsService.SaveTcpConnectionsDynamic`, `IMachineSettingsService.SaveSerialPortsDynamic` | N/A |
| Rows | DataGrid | Shows the list `Rows` | N/A (binding only) | N/A | N/A |

### 36.43 DeviceSettingsView

File: `Nova.Wpf.App/Views/Pages/Settings/DeviceSettingsView.xaml`. View model or class: `DeviceSettingsViewModel` (parts of the view bind to: `DeviceModeItem`, `MaintenanceStationItem`). Live PLC source: `MAIN.runmode.*`, bypass BOOLs.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| IsOn | ToggleButton | Switches `IsOn` | N/A (binding only) | N/A | N/A |
| Edit | Button | Starts editing | EditCommand → `DeviceSettingsViewModel.Edit` | `IMachineModeLink.Read`, `IMachineContext.SetBypass`, `IMachineContext.GetBypass` | `MAIN.runmode.*` |
| Save | Button | Checks and saves the edited values | SaveCommand → `DeviceSettingsViewModel.Save` | `IMachineModeLink.Read`, `IMachineModeLink.ApplyAsync`, `IMachineContext.SetBypass`, `IMachineContext.GetBypass` | `MAIN.runmode.*`, `MAIN.runmode.eRequest`, `BypassVariables.*`, `MAIN.safetycall.*_Bypass` |
| Modes | ItemsControl | Shows the list `Modes` | N/A (binding only) | N/A | N/A |
| Select Mode | Button | Action: select mode (no comment in the code) | SelectModeCommand → `DeviceSettingsViewModel.SelectMode` | N/A | N/A |
| MaintenanceStations | ItemsControl | Stations 1 and 2, picked when Maintenance Mode is selected. | N/A (binding only) | N/A | N/A |
| IsSelected | CheckBox | Switches `IsSelected` | N/A (binding only) | N/A | N/A |
| Bypasses | ItemsControl | Shows the list `Bypasses` | N/A (binding only) | N/A | N/A |

### 36.44 DigitalIoView

File: `Nova.Wpf.App/Views/Pages/Settings/DigitalIoView.xaml`. View model or class: `DigitalIoViewModel`. Live PLC source: `GVL_Inputs.Inputs`, `GVL_Outputs.Outputs`, read every 200 ms.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| StatusIndicator | StatusIndicator | Shows a state set by a style or trigger | N/A (binding only) | N/A | N/A |
| Toggle Output | ToggleButton | Switches `IsOn` | ToggleOutputCommand → `DigitalIoViewModel.ToggleOutput` | `IDigitalIOService.WriteOutputAsync` | `GVL_Outputs.Outputs[i]` |
| Input Name | TextBox | Shows or edits `InputSearch` | `OnInputSearchChanged` (selection or value change) | N/A | N/A |
| (CircleX icon) | Button | Action: clear input search (no comment in the code) | ClearInputSearchCommand → `DigitalIoViewModel.ClearInputSearch` | N/A | N/A |
| Inputs | ItemsControl | Shows the list `Inputs` | N/A (binding only) | N/A | N/A |
| Output Name | TextBox | Shows or edits `OutputSearch` | `OnOutputSearchChanged` (selection or value change) | N/A | N/A |
| (CircleX icon) | Button | Action: clear output search (no comment in the code) | ClearOutputSearchCommand → `DigitalIoViewModel.ClearOutputSearch` | N/A | N/A |
| Outputs | ItemsControl | Shows the list `Outputs` | N/A (binding only) | N/A | N/A |

### 36.45 SettingsGroupView

File: `Nova.Wpf.App/Views/Pages/Settings/SettingsGroupView.xaml`. View model or class: `SettingsGroupViewModel`.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| SelectedTab | TabControl | Shows `SelectedTab` | `OnSelectedTabChanged` (selection or value change) | N/A | N/A |

### 36.46 SettingsView

File: `Nova.Wpf.App/Views/Pages/Settings/SettingsView.xaml`. View model or class: `SettingsViewModel`.

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| SelectedTab | TabControl | Shows `SelectedTab` | `OnSelectedTabChanged` (selection or value change) | N/A | N/A |

### 36.47 AudioShellView

File: `Nova.Wpf.App/Views/Shells/AudioShellView.xaml`. View model or class: `AudioShellViewModel` (parts of the view bind to: `AudioNavItem`). Live PLC source: `GVL_Module.eStationState` (machine state behind Start / Pause / Stop).

| Control Name | Control Type | Purpose | Event Handler | Backend Method | TwinCAT Variable |
|---|---|---|---|---|---|
| NavItems | ItemsControl | The six menu buttons, in the order slide 42 draws them. | N/A (binding only) | N/A | N/A |
| Navigate | Button | Action: navigate (no comment in the code) | NavigateCommand → `AudioShellViewModel.Navigate` | `INavigationService.NavigateTo` | N/A |
| Start / resume the machine | Button | Start, or resume when paused. | StartMachineCommand → `AudioShellViewModel.StartMachineAsync` | `IRmsSyncService.CheckAndSyncAsync`, `IMachineOrchestrator.StartAutoAsync` | `MAIN.bStartPb` (pulse) |
| Pause the machine | Button | Action (no comment in the code) | PauseMachineCommand → `AudioShellViewModel (lambda)` | `IMachineOrchestrator.Pause` | `MAIN.bPausePb` (pulse) |
| Stop the machine | Button | Stop. Slide 47: the machine stops and HIVE goes to downtime, but the operator's badge is recorded first - "every time when pressing the stop button on GUI will pop up to record operator ID". | StopMachineCommand → `AudioShellViewModel.StopMachine` | `IMachineOrchestrator.Stop`, `IHiveStatePrompt.RecordStopDowntime` | `MAIN.bStopPb` (pulse) |
| Change User | Button | Level chip. Slide 44 makes this the login control ("Click for pop up"). | ChangeUserCommand → `AudioShellViewModel.ChangeUser` | `IAppSession.Logout` | N/A |
| HIVE machine state | Button | HIVE chip. Slide 49: "HIVE status bar shows current status. | ChangeHiveStateCommand → `AudioShellViewModel.ChangeHiveState` | `IHiveStatePrompt.ShowStateChange` | N/A |

---

## 37. Glossary

| Term | Meaning |
|---|---|
| ACS | Position in the axis's own coordinates |
| ADS | Beckhoff's protocol between programs and the PLC |
| AMS Net ID | Address of a TwinCAT system |
| AOI | Automatic optical inspection |
| Binding | Connection between a control and a property |
| CCD | Camera |
| CNC | Computer numerical control: here the two dispensing channels |
| Code-behind | The `.xaml.cs` file of a view |
| Command | Object that a button executes |
| Container | The object that creates and holds all services |
| Converter | Class that changes a value on its way to the screen |
| DataContext | The object that a view's bindings use |
| DataTemplate | Rule: this ViewModel type is drawn by this view |
| DFM | The customer's specification of the software |
| Dispatcher | The queue of the UI thread |
| Echo | A value from the PLC that is written back by mistake |
| FB, GVL, POU | Function block, global variable list, program unit of a PLC |
| Gantry | An axis group that carries a tool |
| Handle | Number for a symbol in ADS |
| HIVE | The customer's monitoring system |
| HMI | Human-machine interface: this application |
| Interface | List of methods without code. A class implements it |
| MES | The factory's production control system |
| MVVM | Model - View - ViewModel |
| Notification | Message of the PLC about a changed value |
| OEE | Overall equipment effectiveness |
| Pulse | TRUE for a short time, then FALSE |
| RMS | Recipe management system |
| Rising edge | Change from FALSE to TRUE |
| Route | Entry that lets two TwinCAT systems reach each other |
| Runtime | The running PLC |
| SDK-style project | Short `.csproj` that takes all files of its folder |
| Singleton | Object that exists once |
| Struct mirror | C# struct with the same memory layout as a PLC struct |
| Subscription | Standing order for notifications |
| Symbol | Full name of a PLC variable |
| Symbol map | `PlcSymbols.json` and `PlcSymbolMap` |
| UI thread | The one thread that may touch controls |
| UserControl | A reusable piece of screen |
| XAE, XAR | TwinCAT engineering, TwinCAT runtime |
| XAML | The language of WPF screens |

---

## 38. Appendix and Code References

### 38.1 Tracking list of the inspection

"Indexed" means: read by a script that listed classes, comments, members, bindings and calls. "Read" means: the parts used in this manual were read by the author. No file is pending. Files that were only indexed are described by their own comments in section 34.

| Area | Files | Indexed | Read |
|---|---|---|---|
| `Nova.Wpf.App` start, navigation, templates | `App.xaml(.cs)`, `MainWindow`, `DataTemplates.xaml` | yes | yes |
| `Nova.Wpf.App\Services\Twincat` | all | yes | connection, mapping, devices, machine, conversion; the others partly |
| `Nova.Wpf.App\Services` (other) | all | yes | partly |
| `Nova.Wpf.App\Views`, `Calibrations` | all XAML | yes, every control | shell, Setting, Manual, Static & Dynamic; the others partly |
| `Nova.ViewModels` | all | yes | shell, page and tab bases, Setting, Manual; the others partly |
| `Nova.Abstractions` | all | yes | the interfaces that are quoted |
| `Nova.Wpf.UI` | all | yes | styles, icons, translation |
| `Nova.Alarm` | all | yes | `PlcSubscriptions` completely |
| `Nova.Hive` | all | yes | see `SOP_HIVE.md` |
| `Master.*`, `Nova.RemoteQualification` | all | yes | start-up and configuration parts |
| `Teal.Library.*` | all | yes | card, servo, stepper, cylinder, vacuum, TCP commands |
| `PlcSymbols.json`, `App.config`, `NLog.config`, `NuGet.config`, `Directory.Build.targets`, project files | all | yes | yes |
| `Master.DB.Scripts\*.sql` | 7 files | names and purpose | no |
| `Localization\*.resx` | 3 languages | keys and English texts | translations not checked |
| `References\*.dll`, `packages\` | binary | names only | not readable |
| `_removed\` | old copies | no | not part of the build |

### 38.2 Final code of the exercises

The complete files after exercise 15, to compare with your own. The small view and interface files are complete in the exercises.

**`Nova.Abstractions/Services/Plc/ITrainingService.cs`**

```csharp
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Nova.Abstractions.Services
{
    /// <summary>What the Training page needs from the machine. No TwinCAT type appears here.</summary>
    public interface ITrainingService
    {
        /// <summary>Sends the start request.</summary>
        Task StartAsync();

        /// <summary>Reads the temperature once.</summary>
        Task<double> ReadTemperatureAsync();

        /// <summary>Writes the set point and reads it back.</summary>
        Task<double> WriteSetPointAsync(double value);

        /// <summary>Raised when a value or the PLC connection changed. Comes on a background thread.</summary>
        event EventHandler Changed;

        /// <summary>Subscribes the live values until the returned handle is disposed.</summary>
        IDisposable Follow();

        /// <summary>The values the PLC last pushed. Does not talk to the PLC.</summary>
        TrainingStatus Read();

        /// <summary>Writes the mode the operator picked.</summary>
        Task WriteModeAsync(int mode);
    }

    /// <summary>One picture of the live values.</summary>
    public sealed class TrainingStatus
    {
        public bool IsLive { get; set; }

        public int Count { get; set; }

        public bool LampOn { get; set; }

        public int Mode { get; set; }

        public IReadOnlyList<double> Values { get; set; } = new double[0];

        /// <summary>Why nothing is live, in words for the operator. Empty while live.</summary>
        public string Reason { get; set; } = string.Empty;
    }
}
```

**`Nova.Wpf.App/Services/Twincat/Training/TwincatTrainingService.cs`**

```csharp
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Nova.Abstractions.Services;
using Nova.Alarm;
using Nova.Wpf.App.Services.Twincat.Mapping;
using Teal.Library.Log;

namespace Nova.Wpf.App.Services.Twincat
{
    /// <summary>The Training page's values and commands, over the TwinCAT variables of the symbol map.</summary>
    public sealed class TwincatTrainingService : ITrainingService, IDisposable
    {
        private readonly TwincatPlcConnection _plc;
        private readonly TrainingSymbols _names;
        private readonly PlcSubscriptions _subscriptions;

        public event EventHandler Changed;

        public TwincatTrainingService(TwincatPlcConnection plc, PlcSubscriptions subscriptions, TrainingSymbols names)
        {
            _plc = plc ?? throw new ArgumentNullException(nameof(plc));
            _subscriptions = subscriptions ?? throw new ArgumentNullException(nameof(subscriptions));
            _names = names ?? new TrainingSymbols();

            _subscriptions.ValueChanged += OnValueChanged;
            _subscriptions.LiveChanged += OnLiveChanged;
        }

        public Task StartAsync()
        {
            return Task.Run(() =>
            {
                string symbol = Require(_names.Start, "Start");
                _plc.WriteSymbol(symbol, true);
                try
                {
                    Thread.Sleep(200);
                }
                finally
                {
                    _plc.WriteSymbol(symbol, false);
                }

                Logger.WriteLog(LogType.Info, "PLC", "Training", "Start pressed.", string.Empty);
            });
        }

        /// <summary>The mapped name, or an error that says what is missing. Also refuses while the PLC is away.</summary>
        private string Require(string symbol, string entry)
        {
            if (!PlcSymbolMap.Has(symbol))
                throw new InvalidOperationException("Training." + entry + " is blank in Data\\" + PlcSymbolMap.FileName + ".");
            if (!_plc.IsConnected)
                throw new InvalidOperationException("the PLC at " + _plc.Address + " is not reachable or not in Run");

            return symbol.Trim();
        }

        public Task<double> ReadTemperatureAsync()
        {
            return Task.Run(() =>
                Convert.ToDouble(_plc.ReadSymbol(Require(_names.Temperature, "Temperature"))));
        }

        public Task<double> WriteSetPointAsync(double value)
        {
            return Task.Run(() =>
            {
                string symbol = Require(_names.SetPoint, "SetPoint");
                _plc.WriteSymbol(symbol, (float)value);           // the PLC variable is REAL, so write a float
                return Convert.ToDouble(_plc.ReadSymbol(symbol)); // what the PLC really holds now
            });
        }

        /// <summary>Name and C# type of every live value. The type must be the exact match of the PLC type.</summary>
        private List<KeyValuePair<string, Type>> LiveSymbols()
        {
            var symbols = new List<KeyValuePair<string, Type>>();
            Action<string, Type> add = (symbol, type) =>
            {
                if (PlcSymbolMap.Has(symbol))
                    symbols.Add(new KeyValuePair<string, Type>(symbol.Trim(), type));
            };

            add(_names.Count, typeof(int));        // DINT
            add(_names.LampOn, typeof(bool));      // BOOL
            add(_names.Mode, typeof(short));       // INT
            foreach (string value in _names.Values ?? new List<string>())
                add(value, typeof(float));         // REAL
            return symbols;
        }

        public IDisposable Follow()
        {
            return _subscriptions.Follow(LiveSymbols());
        }

        public TrainingStatus Read()
        {
            var status = new TrainingStatus { IsLive = _subscriptions.IsLive };
            if (!status.IsLive)
            {
                status.Reason = _subscriptions.NotLiveReason ?? "PLC not connected";
                return status;
            }

            status.Count = _subscriptions.Get<int>(PlcSymbolMap.Of(_names.Count));
            status.LampOn = _subscriptions.Get<bool>(PlcSymbolMap.Of(_names.LampOn));
            status.Mode = _subscriptions.Get<short>(PlcSymbolMap.Of(_names.Mode));
            var values = new List<double>();
            foreach (string value in _names.Values ?? new List<string>())
                values.Add(_subscriptions.Get<float>(PlcSymbolMap.Of(value)));
            status.Values = values;
            return status;
        }

        // ADS thread: no PLC call, no lock, no UI here. Only pass the news on.
        private void OnValueChanged(object sender, string symbol)
        {
            foreach (KeyValuePair<string, Type> mine in LiveSymbols())
            {
                if (string.Equals(mine.Key, symbol, StringComparison.OrdinalIgnoreCase))
                {
                    Changed?.Invoke(this, EventArgs.Empty);
                    return;
                }
            }
        }

        private void OnLiveChanged(object sender, EventArgs e)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }

        public Task WriteModeAsync(int mode)
        {
            return Task.Run(() => _plc.WriteSymbol(Require(_names.Mode, "Mode"), (short)mode)); // INT = short
        }

        /// <summary>Called by the DI container when the application closes.</summary>
        public void Dispose()
        {
            _subscriptions.ValueChanged -= OnValueChanged;
            _subscriptions.LiveChanged -= OnLiveChanged;
        }
    }
}
```

**`Nova.ViewModels/Pages/Training/TrainingViewModel.cs`**

```csharp
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Nova.Abstractions.Data;
using Nova.Abstractions.Services;
using Nova.ViewModels.Common;
using Nova.ViewModels.Pages.Audio;

namespace Nova.ViewModels.Pages.Training
{
    /// <summary>The Training page: one main tab of the indicator bar.</summary>
    public sealed partial class TrainingViewModel : AudioPageViewModel, ITabHost
    {
        private bool _isOnScreen;

        [ObservableProperty]
        private TabItemViewModel _selectedTab;

        public TrainingViewModel(IAppSession session, IDialogService dialog, ITrainingService training)
            : base(session)
        {
            Tabs.Add(new TabItemViewModel("Monitor", "Activity", new TrainingMonitorViewModel(dialog, training)));
            Tabs.Add(new TabItemViewModel("Setup", "Settings2", new TrainingSetupViewModel(dialog, training)));
            SelectedTab = Tabs[0];
        }

        public override AppPageNames PageName => AppPageNames.Training;

        public string Heading => "Training page";

        public ObservableCollection<TabItemViewModel> Tabs { get; } = new ObservableCollection<TabItemViewModel>();

        partial void OnSelectedTabChanged(TabItemViewModel oldValue, TabItemViewModel newValue)
        {
            if (!_isOnScreen)
                return;

            oldValue?.Deactivate();
            newValue?.Activate();
        }

        public override void OnNavigatedTo()
        {
            base.OnNavigatedTo();
            _isOnScreen = true;
            SelectedTab?.Activate();
        }

        public override void OnNavigatedFrom()
        {
            _isOnScreen = false;
            SelectedTab?.Deactivate();
            base.OnNavigatedFrom();
        }
    }
}
```

**`Nova.ViewModels/Pages/Training/TrainingMonitorViewModel.cs`**

```csharp
using System;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nova.Abstractions.Services;
using Nova.ViewModels.Common;

namespace Nova.ViewModels.Pages.Training
{
    /// <summary>The Training page's Monitor tab: buttons and live values.</summary>
    public sealed partial class TrainingMonitorViewModel : ObservableObject, IActivatableTab
    {
        private readonly IDialogService _dialog;
        private readonly ITrainingService _training;
        private readonly SynchronizationContext _ui = SynchronizationContext.Current; // the UI thread
        private IDisposable _following;                                               // not null while on screen

        public TrainingMonitorViewModel(IDialogService dialog, ITrainingService training)
        {
            _dialog = dialog;
            _training = training;
            TestCommand = new RelayCommand(Test);
            StartCommand = new AsyncRelayCommand(StartAsync, () => CanStart);
            ReadTemperatureCommand = new AsyncRelayCommand(ReadTemperatureAsync);
        }

        // ---- Exercise 3: a button ----------------------------------------------------------

        public IRelayCommand TestCommand { get; }

        [ObservableProperty]
        private int _clicks;

        private void Test()
        {
            Clicks++;
        }

        // ---- Exercise 4: a button that calls the backend -----------------------------------

        public IAsyncRelayCommand StartCommand { get; }

        private bool CanStart => _training != null && IsLive;

        [ObservableProperty]
        private string _message = string.Empty;

        private async Task StartAsync()
        {
            if (!_dialog.Confirm("Send the start request to the PLC?", "Training"))
                return;

            try
            {
                await _training.StartAsync();
                Message = "Start request sent at " + DateTime.Now.ToString("HH:mm:ss") + ".";
            }
            catch (Exception ex)
            {
                Message = "Start request failed.";
                _dialog.ShowError("The start request could not be sent: " + ex.Message, "Training");
            }
        }

        // ---- Exercise 6: read once ---------------------------------------------------------

        public IAsyncRelayCommand ReadTemperatureCommand { get; }

        [ObservableProperty]
        private string _temperatureText = "-";

        private async Task ReadTemperatureAsync()
        {
            try
            {
                double value = await _training.ReadTemperatureAsync();
                TemperatureText = value.ToString("0.0") + " °C";
            }
            catch (Exception ex)
            {
                TemperatureText = "-";
                _dialog.ShowError("The temperature could not be read: " + ex.Message, "Training");
            }
        }

        // ---- Exercise 9: a subscribed value in a label -------------------------------------

        [ObservableProperty]
        private string _countText = "-";

        // ---- Exercise 10: a status indicator -----------------------------------------------

        [ObservableProperty]
        private bool _isLampOn;

        // ---- Exercise 12: a table ----------------------------------------------------------

        public ObservableCollection<TrainingValueRow> Rows { get; } = new ObservableCollection<TrainingValueRow>();

        // ---- Exercise 14: the connection ---------------------------------------------------

        [ObservableProperty]
        private bool _isLive;

        [ObservableProperty]
        private string _connectionText = "Waiting for PLC";

        partial void OnIsLiveChanged(bool value)
        {
            StartCommand.NotifyCanExecuteChanged();
        }

        /// <summary>The tab came on screen.</summary>
        public void Activate()
        {
            if (_training == null || _following != null)
                return;

            _training.Changed += OnTrainingChanged;
            _following = _training.Follow();
            Refresh();
        }

        /// <summary>The tab left the screen.</summary>
        public void Deactivate()
        {
            if (_following == null)
                return;

            _training.Changed -= OnTrainingChanged;
            _following.Dispose();
            _following = null;
        }

        // Background thread: hand over to the UI thread before touching any property.
        private void OnTrainingChanged(object sender, EventArgs e)
        {
            if (_ui == null)
                Refresh();
            else
                _ui.Post(_ => Refresh(), null);
        }

        private void Refresh()
        {
            if (_following == null)
                return; // the tab was left while this call was on its way

            TrainingStatus status = _training.Read();
            CountText = status.IsLive ? status.Count.ToString() : "-";
            IsLampOn = status.IsLive && status.LampOn;
            ShowRows(status);
            IsLive = status.IsLive;
            ConnectionText = status.IsLive ? "PLC connected" : status.Reason;
            if (!status.IsLive)
                TemperatureText = "-";
        }

        private void ShowRows(TrainingStatus status)
        {
            while (Rows.Count < status.Values.Count)
                Rows.Add(new TrainingValueRow(Rows.Count + 1));

            for (int i = 0; i < Rows.Count; i++)
                Rows[i].ValueText = i < status.Values.Count ? status.Values[i].ToString("0.000") : "-";
        }
    }

    /// <summary>One line of the table.</summary>
    public sealed partial class TrainingValueRow : ObservableObject
    {
        public TrainingValueRow(int number)
        {
            Number = number;
        }

        public int Number { get; }

        [ObservableProperty]
        private string _valueText = "-";
    }
}
```

**`Nova.ViewModels/Pages/Training/TrainingSetupViewModel.cs`**

```csharp
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nova.Abstractions.Services;
using Nova.ViewModels.Common;

namespace Nova.ViewModels.Pages.Training
{
    /// <summary>The Training page's Setup tab: values the operator sends to the PLC.</summary>
    public sealed partial class TrainingSetupViewModel : ObservableObject, IActivatableTab
    {
        private readonly IDialogService _dialog;
        private readonly ITrainingService _training;
        private readonly SynchronizationContext _ui = SynchronizationContext.Current;
        private IDisposable _following;
        private bool _showingPlcValue; // true while the screen copies the PLC's mode: nothing is written back

        public TrainingSetupViewModel(IDialogService dialog, ITrainingService training)
        {
            _dialog = dialog;
            _training = training;
            WriteSetPointCommand = new AsyncRelayCommand(WriteSetPointAsync);
        }

        // ---- Exercise 7: write a value -----------------------------------------------------

        private const double MinSetPoint = 0;
        private const double MaxSetPoint = 80;

        public IAsyncRelayCommand WriteSetPointCommand { get; }

        [ObservableProperty]
        private string _setPointText = string.Empty;

        [ObservableProperty]
        private string _setPointResult = string.Empty;

        private async Task WriteSetPointAsync()
        {
            double value;
            if (!double.TryParse((SetPointText ?? string.Empty).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                || !(value >= MinSetPoint && value <= MaxSetPoint))
            {
                _dialog.ShowWarning("Enter a number from " + MinSetPoint + " to " + MaxSetPoint + ".", "Training");
                return;
            }

            try
            {
                double inPlc = await _training.WriteSetPointAsync(value);
                SetPointResult = "The PLC now holds " + inPlc.ToString("0.0", CultureInfo.InvariantCulture) + " °C";
            }
            catch (Exception ex)
            {
                SetPointResult = "Not written.";
                _dialog.ShowError("The set point could not be written: " + ex.Message, "Training");
            }
        }

        // ---- Exercise 11: a dropdown both ways ---------------------------------------------

        public IReadOnlyList<TrainingMode> Modes { get; } = new[]
        {
            new TrainingMode(0, "Off"),
            new TrainingMode(1, "Slow"),
            new TrainingMode(2, "Fast"),
        };

        [ObservableProperty]
        private TrainingMode _selectedMode;

        partial void OnSelectedModeChanged(TrainingMode value)
        {
            if (_showingPlcValue || value == null || _training == null)
                return;

            _ = WriteModeAsync(value);
        }

        private async Task WriteModeAsync(TrainingMode mode)
        {
            try
            {
                await _training.WriteModeAsync(mode.Value);
            }
            catch (Exception ex)
            {
                _dialog.ShowError("The mode could not be written: " + ex.Message, "Training");
                Refresh(); // back to what the PLC has
            }
        }

        private void Refresh()
        {
            if (_following == null)
                return;

            TrainingStatus status = _training.Read();
            _showingPlcValue = true;
            try
            {
                SelectedMode = status.IsLive ? Modes.FirstOrDefault(m => m.Value == status.Mode) : null;
            }
            finally
            {
                _showingPlcValue = false;
            }
        }

        private void OnTrainingChanged(object sender, EventArgs e)
        {
            if (_ui == null)
                Refresh();
            else
                _ui.Post(_ => Refresh(), null);
        }

        /// <summary>The tab came on screen.</summary>
        public void Activate()
        {
            if (_training == null || _following != null)
                return;

            _training.Changed += OnTrainingChanged;
            _following = _training.Follow();
            Refresh();
        }

        /// <summary>The tab left the screen.</summary>
        public void Deactivate()
        {
            if (_following == null)
                return;

            _training.Changed -= OnTrainingChanged;
            _following.Dispose();
            _following = null;
        }
    }

    /// <summary>One choice of the dropdown: the number the PLC uses and the words the operator sees.</summary>
    public sealed class TrainingMode
    {
        public TrainingMode(int value, string name)
        {
            Value = value;
            Name = name;
        }

        public int Value { get; }

        public string Name { get; }
    }
}
```

### 38.3 Can you do it alone? (acceptance check)

| No. | I can... | Section | Exercise |
|---|---|---|---|
| 1 | run the application | 4 | 33.0 |
| 2 | explain the architecture | 6 | - |
| 3 | find any screen | 9, 34 | - |
| 4 | create a main tab | 11 | 1 |
| 5 | create child pages | 12 | 2 |
| 6 | add controls | 13 | 3, 10, 11, 12 |
| 7 | create a click action | 13.6, 14 | 3 |
| 8 | connect a backend method | 15 | 4 |
| 9 | add a TwinCAT mapping | 19 | 5 |
| 10 | read a value | 20 | 6 |
| 11 | write a value | 21 | 7 |
| 12 | subscribe | 22, 23 | 8 |
| 13 | show live values | 24 | 9, 10, 12 |
| 14 | send UI values to the PLC | 25, 26 | 7, 11 |
| 15 | handle errors and loss of connection | 29, 30 | 14 |
| 16 | release subscriptions | 23.4 | 13 |
| 17 | reuse existing parts | 27 | 15 |
| 18 | build | 31 | - |
| 19 | test | 32 | every exercise |
| 20 | deploy | 31.3 | - |
| 21 | create an event-based page with TwinCAT | 39 | 39.5 |

### 38.4 Existing behaviour and recommendations

| Recommendation of this manual | Today |
|---|---|
| Unit tests for the ViewModels with fake services | None |
| Never leave sections of the map null when `PlcSymbols.json` is damaged: return `new PlcSymbolMap().Normalised()` in the two error branches of `PlcSymbolMap.Load` | Such a file stops the start with "Object reference not set to an instance of an object" |
| Add `Commands.Heartbeat` to the map as soon as the PLC has the variable | The PLC cannot notice that the HMI hangs |
| Remove unused V3 files from `Data`, above all `Users.csv`, which holds account passwords in plain text | They are still in the repository and are shipped |
| `BypassAccessLevels` = `false` in the committed `App.config` | `true` |

### 38.5 Keep this manual correct

When you add a screen, a button or a PLC variable, change sections 9, 10, 35 and 36 in the same commit, and add a line to the revision history.

---

## 39. Event-Based Pages (WinForms Style) with TwinCAT

This section is for you if you know Windows Forms: drag a button, double-click it, write code in `button1_Click`. A WPF page can be written the same way. This application has two such pages today, by a decision of 2026-12-29:

| Page | File with all the code |
|---|---|
| Config > Calibration > 9-Point | `Nova.Wpf.App\Calibrations\NinePoint\NinePointView.xaml.cs` |
| Config > Calibration > Static & Dynamic | `Nova.Wpf.App\Calibrations\StaticDynamic\StaticDynamicView.xaml.cs` |

It is still WPF. No Windows Forms library is used. Only the *way of writing* is the same.

### 39.1 The two styles side by side

| Question | MVVM page (sections 11 to 26) | Event-based page (this section) |
|---|---|---|
| Where is the button's code? | `[RelayCommand]` method in a ViewModel | `StartButton_Click` in the `.xaml.cs` file |
| How does a text get on the screen? | Property + `{Binding}` | `CountText.Text = "5";` |
| Where is the PLC name? | `PlcSymbols.json` + `PlcSymbolMap.cs` | A `const string` at the top of the page's file |
| Who talks to the PLC? | A service behind an interface | The page, through `App.Plc` and `App.PlcLive` |
| Files for one new page | About 8 | 2 new, 4 changed |
| Test without a PLC | Easy: give the ViewModel a fake service | Hard: the page needs the real objects |
| PLC name changed | Edit the JSON file, no build | Change the code and build |
| Start check of the PLC names | Yes (`PlcSymbolCheck`) | **No.** The page itself must say that a name is missing |

**Which one to use?**

- **Event-based:** one small, self-contained page, used in one place, which people must follow without knowing MVVM.
- **MVVM:** everything else, above all when two screens need the same value or the page has lists, translation or many states. It is the normal style of this project.
- Do not mix both styles for the same control. Never set `CountText.Text` in code when the XAML has a binding on it: the assignment removes the binding.

### 39.2 From Windows Forms to WPF

| Windows Forms | Here |
|---|---|
| `Form1.Designer.cs` | The `.xaml` file |
| `(Name)` in the property window | `x:Name="StartButton"` |
| Double-click on the button | `Click="StartButton_Click"` in XAML; with the cursor on the name press F12, and Visual Studio writes the method |
| `button1_Click(object sender, EventArgs e)` | `StartButton_Click(object sender, RoutedEventArgs e)` |
| `label1.Text = "5"` | `CountText.Text = "5"` (`TextBlock`) |
| `textBox1.Text` | `SetPointBox.Text` |
| `button1.Enabled = false` | `StartButton.IsEnabled = false` |
| `panel1.Visible = false` | `Panel1.Visibility = Visibility.Collapsed` |
| `label1.BackColor = Color.Red` | `LampLight.Fill = Brushes.Red`, or a theme colour with `SetResourceReference` |
| `checkBox1.Checked` | `CheckBox1.IsChecked == true` |
| `comboBox1_SelectedIndexChanged` | `SelectionChanged` |
| `textBox1_KeyDown`, `Keys.Enter` | `KeyDown`, `Key.Enter` |
| `Form_Load` | `Loaded` |
| `Form_Closed` | `Unloaded` |
| `this.Invoke(...)` / `BeginInvoke` | `Dispatcher.BeginInvoke(new Action(ShowValues))` |
| `BackgroundWorker` | `await Task.Run(() => ...)` |
| `Timer` with `Tick` | `DispatcherTimer`. **Not for reading the PLC**: subscribe instead |
| `MessageBox.Show(...)` | `App.Dialog.ShowInfo`, `ShowWarning`, `ShowError`, `Confirm` |
| `new Form2().ShowDialog()` | A `Window` with `ShowDialog()`; existing: `Nova.Hive\Dialogs\ChoiceDialog.xaml.cs` |

Three differences that surprise a Windows Forms developer:

1. **Position.** Do not place controls with X and Y. Use `Grid` and `StackPanel`, so that the page fits every screen size.
2. **The page is made again.** When you leave the page and come back, WPF creates a **new** view. Fields and typed texts are gone. Keep a value that must survive in the PLC or in a store.
3. **`Loaded` can come more than once** for the same view. Never subscribe twice. The pattern in 39.4 handles it.

### 39.3 The four shared objects

`App.xaml.cs` sets them once at start. Every event-based page uses them directly:

File: `Nova.Wpf.App/App.xaml.cs`

```csharp
// For the calibration tabs that are plain code-behind (Calibrations\NinePoint, Calibrations\StaticDynamic):
// the shared PLC connection, its live values, the dialogs and the machine state. Set once in OnStartup.
internal static TwincatPlcConnection Plc { get; private set; }
internal static PlcSubscriptions PlcLive { get; private set; }
internal static IDialogService Dialog { get; private set; }
internal static IMachineOrchestrator Machine { get; private set; }

```

| Object | Use it for | Main calls |
|---|---|---|
| `App.Plc` | One read or one write, now | `ReadSymbol(name)`, `WriteSymbol(name, value)` |
| `App.PlcLive` | Values that change by themselves | `Follow(...)`, `ValueChanged`, `LiveChanged`, `Get<T>`, `TryGet<T>`, `IsLive`, `NotLiveReason`, `IsMissing` |
| `App.Dialog` | Messages and questions | `ShowInfo`, `ShowWarning`, `ShowError`, `Confirm` |
| `App.Machine` | Machine state | `IsAutoRunning`, `CurrentStatus`, `OnMachineStatusChanged` |

They are `internal`, so only code in `Nova.Wpf.App` can use them. **Do not create a second ADS client.** Everything shares one connection.

### 39.4 How it talks to TwinCAT

```mermaid
sequenceDiagram
  participant O as Operator
  participant P as Page (.xaml.cs)
  participant W as Worker thread
  participant T as TwinCAT PLC
  Note over P,T: The page opens
  P->>T: App.PlcLive.Follow(names)
  T-->>P: ValueChanged (other thread)
  P->>P: Dispatcher.BeginInvoke(ShowValues)
  Note over O,T: The operator presses Start
  O->>P: StartButton_Click
  P->>W: await Task.Run
  W->>T: WriteSymbol TRUE, 200 ms, FALSE
  W-->>P: done, or an exception
  P->>O: message, buttons on again
  Note over P,T: The page is left
  P->>T: Dispose: no more values
```

There are four tasks. Each has one fixed pattern:

| Task | Pattern | Method in the example |
|---|---|---|
| Show a live value | `Follow` when shown, `ValueChanged` event, `Dispatcher.BeginInvoke`, `Get<T>`, `Dispose` when hidden | `Shown`, `PlcValueChanged`, `ShowValues`, `Hidden` |
| Read once | `Task.Run` + `App.Plc.ReadSymbol` + `Convert` | `ReadButton_Click` |
| Write a value | Check, `Task.Run` + `App.Plc.WriteSymbol`, read back | `WriteSetPoint` |
| Send a request (rising edge) | TRUE, 200 ms, FALSE in `finally` | `Pulse` |

**Types.** The C# type must have the size of the PLC type:

| PLC | In `Follow` and `Get<T>` | To write | After `ReadSymbol` |
|---|---|---|---|
| BOOL | `typeof(bool)` | `true` | `Convert.ToBoolean(...)` |
| INT, enum | `typeof(short)` | `(short)value` | `Convert.ToInt16(...)` |
| DINT | `typeof(int)` | an `int` | `Convert.ToInt32(...)` |
| REAL | `typeof(float)` | `(float)value` | `Convert.ToSingle(...)` |
| LREAL | `typeof(double)` | a `double` | `Convert.ToDouble(...)` |
| STRING(80) | `typeof(PlcString80)`, then `.Text` | see section 19.4 | `Convert.ToString(...)` |
| A struct | A C# struct with the same layout, as `ST_NinePointStatus` | member by member, by name | member by member |

> **Silent mistake.** `Get<int>` on a value followed as `short` gives no error. It gives 0. Use the same type in `Follow` and in `Get<T>`.

### 39.5 Complete example: the "Events" page

A new main tab with live values, a one-time read, a checked write, a mode box and a Start button. It needs none of the exercises of section 33, only the PLC variables `GVL_Training` of 33.0 in **your own test PLC**.

| Control | Event | What it does | PLC variable |
|---|---|---|---|
| `CountText` | `PlcValueChanged` | Live number | `GVL_Training.nCount` (DINT) |
| `LampLight` | `PlcValueChanged` | Green / grey | `GVL_Training.bLampOn` (BOOL) |
| `ReadButton` | `Click` | One read | `GVL_Training.fTemperature` (REAL) |
| `SetPointBox` | `KeyDown` (Enter) | Same as Write | `GVL_Training.fSetPoint` (REAL) |
| `WriteButton` | `Click` | Check, write, read back | `GVL_Training.fSetPoint` (REAL) |
| `ModeBox` | `SelectionChanged` | Shows and writes the mode | `GVL_Training.nMode` (INT) |
| `StartButton` | `Click` | Question, then a pulse | `GVL_Training.bStart` (BOOL) |

**Steps**

1. Add `EventDemo` to the enum of the page names.
2. Create the folder `Nova.Wpf.App\Views\Pages\EventDemo`. Add > User Control (WPF), name `EventDemoView`. Replace the content of both files.
3. Add the button of the bar in `AudioShellViewModel.cs`.
4. Tell WPF which view belongs to the page in `DataTemplates.xaml`.
5. Add the case in the page factory of `App.xaml.cs`.
6. Build, start, press **Events**.

**Files to create** (2): `Nova.Wpf.App/Views/Pages/EventDemo/EventDemoView.xaml`, `Nova.Wpf.App/Views/Pages/EventDemo/EventDemoView.xaml.cs`

**Files to modify** (4): `Nova.Abstractions/Data/AppPageNames.cs`, `Nova.ViewModels/Shells/AudioShellViewModel.cs`, `Nova.Wpf.App/App.xaml.cs`, `Nova.Wpf.App/DataTemplates.xaml`

**Code 39.1 - change** `Nova.Abstractions/Data/AppPageNames.cs`

```diff
         Data,
         Vision,
         Settings,
+        EventDemo,
 
         // Hosted inside the pages above; never routed to directly.
         Manual,
```

**Code 39.2 - new file** `Nova.Wpf.App/Views/Pages/EventDemo/EventDemoView.xaml`

```xml
<UserControl x:Class="Nova.Wpf.App.Views.Pages.EventDemo.EventDemoView"
             xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
             FontFamily="{DynamicResource Audio.FontFamily}"
             Background="Transparent">

    <!-- All code of this page is in EventDemoView.xaml.cs. x:Name = the (Name) of a WinForms control. -->
    <StackPanel Margin="16" HorizontalAlignment="Left" Width="640">
        <TextBlock Style="{StaticResource Audio.Title2}" Text="Event page"/>
        <TextBlock x:Name="ConnectionText" Style="{StaticResource Audio.Body}" Margin="0,4,0,16"/>

        <!-- Live values: the PLC pushes them -->
        <StackPanel Orientation="Horizontal" Margin="0,0,0,12">
            <TextBlock Style="{StaticResource Audio.FieldLabel}" Width="140" Text="Count"/>
            <TextBlock x:Name="CountText" Style="{StaticResource Audio.Body}" Width="120" Text="-"/>
            <Ellipse x:Name="LampLight" Width="18" Height="18" Fill="Gray"/>
            <TextBlock Style="{StaticResource Audio.Body}" Margin="8,0,0,0" Text="Lamp"/>
        </StackPanel>

        <!-- One read, on request -->
        <StackPanel Orientation="Horizontal" Margin="0,0,0,12">
            <TextBlock Style="{StaticResource Audio.FieldLabel}" Width="140" VerticalAlignment="Center" Text="Temperature (°C)"/>
            <TextBlock x:Name="TemperatureText" Style="{StaticResource Audio.Body}" Width="120" VerticalAlignment="Center" Text="-"/>
            <Button x:Name="ReadButton" Style="{StaticResource Audio.FilledButton}" Width="100" Content="Read"
                    Click="ReadButton_Click"/>
        </StackPanel>

        <!-- Write a number -->
        <StackPanel Orientation="Horizontal" Margin="0,0,0,12">
            <TextBlock Style="{StaticResource Audio.FieldLabel}" Width="140" VerticalAlignment="Center" Text="Set point (°C)"/>
            <TextBox x:Name="SetPointBox" Style="{StaticResource Audio.TextBox}" Width="108" Margin="0,0,12,0"
                     KeyDown="SetPointBox_KeyDown"/>
            <Button x:Name="WriteButton" Style="{StaticResource Audio.FilledButton}" Width="100" Content="Write"
                    Click="WriteButton_Click"/>
        </StackPanel>

        <!-- Choose a value -->
        <StackPanel Orientation="Horizontal" Margin="0,0,0,12">
            <TextBlock Style="{StaticResource Audio.FieldLabel}" Width="140" VerticalAlignment="Center" Text="Mode"/>
            <ComboBox x:Name="ModeBox" Style="{StaticResource Audio.ComboBox}" Width="160"
                      SelectionChanged="ModeBox_SelectionChanged"/>
        </StackPanel>

        <!-- A request to the PLC -->
        <StackPanel Orientation="Horizontal" Margin="0,8,0,0">
            <Button x:Name="StartButton" Style="{StaticResource Audio.FilledButton}" Width="140" Content="Start"
                    Click="StartButton_Click"/>
            <TextBlock x:Name="MessageText" Style="{StaticResource Audio.Body}" VerticalAlignment="Center" Margin="12,0,0,0"/>
        </StackPanel>
    </StackPanel>
</UserControl>
```

**Code 39.3 - new file** `Nova.Wpf.App/Views/Pages/EventDemo/EventDemoView.xaml.cs`

```csharp
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Nova.Abstractions.Data;
using Nova.ViewModels.Common;
using Teal.Library.Log;

namespace Nova.Wpf.App.Views.Pages.EventDemo
{
    /// <summary>Says which page this is: DataTemplates.xaml shows EventDemoView for it. It holds nothing.</summary>
    public sealed class EventDemoPage : PageViewModel
    {
        public override AppPageNames PageName => AppPageNames.EventDemo;
    }

    /// <summary>
    /// An event-based page, written like a Windows Form: named controls, event methods, and the PLC
    /// names and calls, all in this one file.
    /// </summary>
    public partial class EventDemoView : UserControl
    {
        // ------------------------------------------------------------------
        //  PLC names
        // ------------------------------------------------------------------
        private const string PlcStart = "GVL_Training.bStart";              // BOOL, rising edge
        private const string PlcTemperature = "GVL_Training.fTemperature";  // REAL
        private const string PlcSetPoint = "GVL_Training.fSetPoint";        // REAL
        private const string PlcCount = "GVL_Training.nCount";              // DINT
        private const string PlcLampOn = "GVL_Training.bLampOn";            // BOOL
        private const string PlcMode = "GVL_Training.nMode";                // INT: 0 Off, 1 Manual, 2 Auto

        private const string PageTitle = "Event page";
        private const int PulseMilliseconds = 200;
        private const float LowestSetPoint = 0;
        private const float HighestSetPoint = 100;

        private IDisposable _following;     // not null while the page is on screen
        private bool _isWorking;            // a button's work is going on
        private bool _isShowingPlcValue;    // the code, not the operator, is changing ModeBox

        public EventDemoView()
        {
            InitializeComponent();

            _isShowingPlcValue = true;
            ModeBox.Items.Add("Off");       // index = the PLC's number
            ModeBox.Items.Add("Manual");
            ModeBox.Items.Add("Auto");
            _isShowingPlcValue = false;

            Loaded += (sender, e) => ShowOrHide();
            Unloaded += (sender, e) => Hidden();
            IsVisibleChanged += (sender, e) => ShowOrHide();
        }

        // ------------------------------------------------------------------
        //  The page comes on screen / goes off screen (Form_Load / Form_Closed)
        // ------------------------------------------------------------------

        private void ShowOrHide()
        {
            if (IsLoaded && IsVisible)
                Shown();
            else
                Hidden();
        }

        private void Shown()
        {
            if (_following != null || App.PlcLive == null)
                return;

            App.PlcLive.ValueChanged += PlcValueChanged;
            App.PlcLive.LiveChanged += PlcLiveChanged;
            _following = App.PlcLive.Follow(new Dictionary<string, Type>
            {
                { PlcCount, typeof(int) },
                { PlcLampOn, typeof(bool) },
                { PlcMode, typeof(short) }
            });

            ShowValues();
        }

        private void Hidden()
        {
            if (_following == null)
                return;

            App.PlcLive.ValueChanged -= PlcValueChanged;
            App.PlcLive.LiveChanged -= PlcLiveChanged;
            _following.Dispose();
            _following = null;
        }

        // ------------------------------------------------------------------
        //  Events from the PLC. They come on another thread: only hand over.
        // ------------------------------------------------------------------

        private void PlcValueChanged(object sender, string symbol)
        {
            if (symbol != null && symbol.StartsWith("GVL_Training.", StringComparison.OrdinalIgnoreCase))
                Dispatcher.BeginInvoke(new Action(ShowValues));
        }

        private void PlcLiveChanged(object sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(ShowValues));
        }

        // ------------------------------------------------------------------
        //  Events from the operator
        // ------------------------------------------------------------------

        private async void StartButton_Click(object sender, RoutedEventArgs e)
        {
            if (!App.Dialog.Confirm("Send Start to the PLC?", PageTitle))
                return;

            await Work("Start sent", () => Pulse(PlcStart));
        }

        private async void ReadButton_Click(object sender, RoutedEventArgs e)
        {
            float temperature = 0;
            bool isRead = await Work("Temperature read",
                () => temperature = Convert.ToSingle(App.Plc.ReadSymbol(PlcTemperature)));

            TemperatureText.Text = isRead ? temperature.ToString("0.0", CultureInfo.InvariantCulture) : "-";
        }

        private async void WriteButton_Click(object sender, RoutedEventArgs e)
        {
            await WriteSetPoint();
        }

        private async void SetPointBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && WriteButton.IsEnabled)
                await WriteSetPoint();
        }

        private async void ModeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isShowingPlcValue || ModeBox.SelectedIndex < 0)
                return;

            short mode = (short)ModeBox.SelectedIndex;
            await Work("Mode written", () => App.Plc.WriteSymbol(PlcMode, mode));
        }

        private async Task WriteSetPoint()
        {
            // Read the boxes here: a worker thread may not touch a control.
            float setPoint;
            if (!float.TryParse(SetPointBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out setPoint)
                || !(setPoint >= LowestSetPoint && setPoint <= HighestSetPoint))
            {
                App.Dialog.ShowWarning("Enter a number from " + LowestSetPoint + " to " + HighestSetPoint + ".", PageTitle);
                SetPointBox.Focus();
                return;
            }

            await Work("Set point written", () =>
            {
                App.Plc.WriteSymbol(PlcSetPoint, setPoint);
                float now = Convert.ToSingle(App.Plc.ReadSymbol(PlcSetPoint));
                if (Math.Abs(now - setPoint) > 0.001f)
                    throw new InvalidOperationException("The PLC holds " + now.ToString(CultureInfo.InvariantCulture) + " instead.");
            });
        }

        // ------------------------------------------------------------------
        //  Work with the PLC, on a worker thread
        // ------------------------------------------------------------------

        /// <summary>Runs the work with the buttons off and shows how it ended. True when it went well.</summary>
        private async Task<bool> Work(string doneText, Action work)
        {
            if (_isWorking)
                return false;

            _isWorking = true;
            MessageText.Text = "Working...";
            ShowValues();
            try
            {
                await Task.Run(work);
                MessageText.Text = doneText;
                Logger.WriteLog(LogType.Info, "PLC", "EventDemo", doneText + ".", string.Empty);
                return true;
            }
            catch (Exception ex)
            {
                MessageText.Text = "Failed";
                Logger.WriteLog(LogType.Error, "PLC", "EventDemo", ex.Message, ex.ToString());
                App.Dialog.ShowError("It did not work: " + ex.Message, PageTitle);
                return false;
            }
            finally
            {
                _isWorking = false;
                ShowValues();
            }
        }

        private static void Pulse(string symbol)
        {
            App.Plc.WriteSymbol(symbol, true);
            try
            {
                Thread.Sleep(PulseMilliseconds);
            }
            finally
            {
                App.Plc.WriteSymbol(symbol, false);
            }
        }

        // ------------------------------------------------------------------
        //  What is on the screen: the only method that shows PLC values
        // ------------------------------------------------------------------

        private void ShowValues()
        {
            if (App.PlcLive == null)
                return;

            int count;
            bool isLive = App.PlcLive.TryGet(PlcCount, out count);

            ConnectionText.Text = isLive ? "PLC connected"
                : !App.PlcLive.IsLive ? "PLC not connected: " + App.PlcLive.NotLiveReason
                : App.PlcLive.IsMissing(PlcCount) ? "The PLC program has no " + PlcCount
                : "Waiting for the PLC";
            CountText.Text = isLive ? count.ToString(CultureInfo.InvariantCulture) : "-";
            LampLight.Fill = isLive && App.PlcLive.Get<bool>(PlcLampOn) ? Brushes.LimeGreen : Brushes.Gray;

            // While a write is going on the box keeps what the operator chose; afterwards it shows the PLC again.
            if (!_isWorking)
            {
                _isShowingPlcValue = true;
                short mode = App.PlcLive.Get<short>(PlcMode, -1);
                ModeBox.SelectedIndex = isLive && mode >= 0 && mode < ModeBox.Items.Count ? mode : -1;
                _isShowingPlcValue = false;
            }

            bool isFree = isLive && !_isWorking;
            StartButton.IsEnabled = isFree;
            ReadButton.IsEnabled = isFree;
            WriteButton.IsEnabled = isFree;
            SetPointBox.IsEnabled = isFree;
            ModeBox.IsEnabled = isFree;
        }
    }
}
```

**Code 39.4 - change** `Nova.ViewModels/Shells/AudioShellViewModel.cs`

```diff
             NavItems.Add(new AudioNavItem(AppPageNames.Data, "Data", "Data", false));
             NavItems.Add(new AudioNavItem(AppPageNames.Vision, "Vision", "Vision", false));
             NavItems.Add(new AudioNavItem(AppPageNames.Settings, "Setting", "Setting", loginGated));
+            NavItems.Add(new AudioNavItem(AppPageNames.EventDemo, "Vision", "Events", false));
 
             ApplyProfile();
             if (_profile != null)
```

**Code 39.5 - change** `Nova.Wpf.App/DataTemplates.xaml`

```diff
                     xmlns:authVm="clr-namespace:Nova.ViewModels.Auth;assembly=Nova.ViewModels"
                     xmlns:authViews="clr-namespace:Nova.Wpf.App.Views.Auth"
                     xmlns:audioVm="clr-namespace:Nova.ViewModels.Pages.Audio;assembly=Nova.ViewModels"
+                    xmlns:eventDemo="clr-namespace:Nova.Wpf.App.Views.Pages.EventDemo"
                     xmlns:audioViews="clr-namespace:Nova.Wpf.App.Views.Pages.Audio">
 
     <!-- Shell Mapping -->
   ...
         <audioViews:AudioSettingsView />
     </DataTemplate>
 
+    <DataTemplate DataType="{x:Type eventDemo:EventDemoPage}">
+        <eventDemo:EventDemoView />
+    </DataTemplate>
+
     <DataTemplate DataType="{x:Type authVm:LoginViewModel}">
         <authViews:LoginView />
     </DataTemplate>
```

**Code 39.6 - change** `Nova.Wpf.App/App.xaml.cs`

```diff
                         return sp.GetRequiredService<AudioVisionViewModel>();
                     case AppPageNames.Settings:
                         return sp.GetRequiredService<AudioSettingsViewModel>();
+                    case AppPageNames.EventDemo:
+                        return new Views.Pages.EventDemo.EventDemoPage();
 
                     default:
                         throw new ArgumentOutOfRangeException(nameof(pageName), pageName,
```

The class `EventDemoPage` is empty on purpose. The navigation needs an object for each page, and the template needs a type to find the view. It is not a ViewModel with logic.

### 39.6 The code explained

| Part | Why it is written like this |
|---|---|
| Constants at the top | All PLC names of the page in one place, with their types |
| `ShowOrHide` | `Loaded` and `IsVisibleChanged` can both come. One method decides |
| `if (_following != null) return;` | Never subscribe twice |
| `Hidden` | `-=` for every `+=`, then `Dispose`. Otherwise the PLC keeps sending for a page nobody sees |
| `Dispatcher.BeginInvoke` | PLC events come on another thread. Touching a control there throws an exception |
| `async void` | Allowed **only** for event methods. All other methods return `Task` |
| Reading `SetPointBox.Text` before `Task.Run` | Inside `Task.Run` no control may be touched |
| `Work(...)` | One place for: buttons off, worker thread, log, error message, buttons on. An exception that leaves an `async void` method would close the application |
| `ShowValues` | The only method that shows PLC values and switches the buttons. You never search who changed a text |
| `_isShowingPlcValue` | When the PLC changes the mode, the code changes the box, and `SelectionChanged` comes too. Without the flag the page would write the value back (section 26) |
| `!(setPoint >= Lowest && setPoint <= Highest)` | Also refuses `NaN` |

After a mode is written, the box may show the old mode for a moment, until the PLC reports the new one. This is correct: the page shows what the PLC holds, not what was clicked.

### 39.7 Test it

| No. | Do | Expected |
|---|---|---|
| 1 | Open the page, PLC off | "PLC not connected: ..." , `-`, all buttons grey |
| 2 | PLC in Run | "PLC connected", the count, buttons on |
| 3 | Change `nCount` and `bLampOn` online | The page follows without a click |
| 4 | Press Read | The temperature with one decimal |
| 5 | Write 42.5, then press Enter in the box | "Set point written"; the PLC holds 42.5 |
| 6 | Write `abc`, `200`, `-1`, `NaN` | A warning each time, nothing written |
| 7 | Change `nMode` online | The box follows; the log has no "Mode written" |
| 8 | Choose a mode | The PLC gets it once |
| 9 | Press Start, answer No, then Yes | No: nothing. Yes: one pulse; a counter on `R_TRIG(bStart)` goes up by one |
| 10 | Remove `nCount` from the PLC | "The PLC program has no GVL_Training.nCount" |
| 11 | Stop the PLC while the page is open | Reason, `-`, buttons grey; it comes back by itself |
| 12 | Leave and open the page five times | Everything still works, no double messages |

What was tested for this manual: the example was compiled, and cases 1, 3, 6, 7, 11 and 12 (opened twice), the answer No of case 9 and the message after a failed write or read were run with simulated values. **Successful reads and writes to a real PLC were not tested.**

### 39.8 The same as a tab of the Calibration page

The two existing pages are tabs, not main pages. For a new one:

1. Create `Nova.Wpf.App\Calibrations\<Name>\<Name>View.xaml` and `.xaml.cs`.
2. In the `.xaml.cs` file, add an empty marker class `<Name>Tab` with the constants `Title` and `Icon`.
3. Add a `DataTemplate` in `CalibrationView.xaml`.
4. Add one line to `App.CalibrationTabs`.

Existing template and marker:

File: `Nova.Wpf.App/Views/Pages/Calibration/CalibrationView.xaml`

```xml
<DataTemplate DataType="{x:Type calibrations:StaticDynamicTab}">
    <calibrations:StaticDynamicView/>
</DataTemplate>
```

File: `Nova.Wpf.App/Calibrations/StaticDynamic/StaticDynamicView.xaml.cs`

```csharp
public sealed class StaticDynamicTab
{
    public const string Title = "Static & Dynamic";
    public const string Icon = "Play";
}
```

A Start that moves the machine needs two things more than the example. The Static & Dynamic tab has both: the button is on only in AUTO with the run mode Calibration, and the page waits for the PLC's answer:

File: `Nova.Wpf.App/Calibrations/StaticDynamic/StaticDynamicView.xaml.cs`

```csharp
private static void WaitForStart()
{
    DateTime giveUpAt = DateTime.UtcNow.AddMilliseconds(StartAnswerMilliseconds);
    while (!Convert.ToBoolean(App.Plc.ReadSymbol(PlcBusy)))
    {
        if (Convert.ToBoolean(App.Plc.ReadSymbol(PlcError)))
            throw new InvalidOperationException("The PLC did not run it: " + App.Plc.ReadSymbol(PlcStatus));
        if (DateTime.UtcNow >= giveUpAt)
            throw new InvalidOperationException("The PLC did not answer Start. Check that the PLC program calls Static_Dynamic.");
        Thread.Sleep(50);
    }
}
```

*No answer is never taken as "started".* The interlocks themselves stay in the PLC.

**Press and hold (jog)** needs both the press and the release event, and also the cases "pointer leaves" and "page left". Existing example: `CncTabView.xaml.cs` (`JogPlus_PreviewMouseDown`, `Jog_Release`). A held bit that the PLC does not clear by itself can keep an axis moving when the application stops. Agree a watchdog with the PLC developer first.

### 39.9 PLC variables of the two existing event-based tabs

They are constants in the code, so they are **not** in `PlcSymbols.json` and not in the sheet of section 35.

| PLC variable | Type (from the comment in the code) | Tab |
|---|---|---|
| `GVL_NinePoint.nStation` | INT 1..4 | NinePoint |
| `GVL_NinePoint.bStart` | BOOL, rising edge | NinePoint |
| `GVL_NinePoint.bStop` | BOOL, rising edge | NinePoint |
| `GVL_NinePoint.bReset` | BOOL, rising edge | NinePoint |
| `GVL_NinePoint.stStatus` | ST_NinePointStatus | NinePoint |
| `MAIN.runmode.eMode` | E_RunMode | NinePoint |
| `GVL_CalTeach.aNinePoint[station].` | rX, rY, rFovZ of one station | NinePoint |
| `GVL_CalTeach.bSave` | BOOL, the PLC clears it | NinePoint |
| `GVL_CalTeach.bSaveDone` | no comment | NinePoint |
| `GVL_CalTeach.bSaveError` | no comment | NinePoint |
| `GVL_CalTeach.nSaveErrId` | no comment | NinePoint |
| `GVL_StaticDynamic.nMode` | INT: 1 static, 2 dynamic | StaticDynamic |
| `GVL_StaticDynamic.nIteration` | INT: vision commands per run | StaticDynamic |
| `GVL_StaticDynamic.bStart` | BOOL, rising edge | StaticDynamic |
| `GVL_StaticDynamic.bEnd` | BOOL, rising edge | StaticDynamic |
| `GVL_StaticDynamic.bStop` | BOOL, rising edge | StaticDynamic |
| `GVL_StaticDynamic.bBusy` | BOOL | StaticDynamic |
| `GVL_StaticDynamic.bDone` | BOOL | StaticDynamic |
| `GVL_StaticDynamic.bError` | BOOL | StaticDynamic |
| `GVL_StaticDynamic.nStep` | INT | StaticDynamic |
| `GVL_StaticDynamic.nCount` | INT: answered OK | StaticDynamic |
| `GVL_StaticDynamic.sStatus` | STRING(80) | StaticDynamic |
| `GVL_StaticDynamic.sReply` | STRING(80) | StaticDynamic |
| `MAIN.runmode.eMode` | E_RunMode | StaticDynamic |

`station` stands for the station number 1 to 4. The members after `aNinePoint[station].` are `rX`, `rY` and `rFovZ`.

### 39.10 Problems and solutions

| Problem | Reason | Solution |
|---|---|---|
| "The calling thread cannot access this object because a different thread owns it" | A control is used inside `Task.Run` or directly in `PlcValueChanged` | Read the control before `Task.Run`; use `Dispatcher.BeginInvoke` |
| The window freezes for a moment | `App.Plc...` is called directly in the click method | Put it in `await Task.Run(...)`, as `Work` does |
| Live value always 0 or `-` | Not in the `Follow` list, or another type in `Get<T>` | Compare both places |
| "The PLC program has no ..." | Wrong name, or the C# type has another size | Compare name and type with the PLC |
| A message comes twice | `+=` twice, or `-=` missing | Pattern `Shown` / `Hidden` |
| The page writes a value nobody chose | Echo of `SelectionChanged` | Flag `_isShowingPlcValue` |
| The application closes after a click | An exception left an `async void` method | `try` / `catch` as in `Work` |
| `'EventDemoView' does not contain a definition for ...` or `InitializeComponent` not found | `x:Class` and the C# namespace or class differ | Make them equal, then rebuild |
| Error in the build: no `StartButton_Click` | The name in XAML has no method | Same name in both files |
| The page shows the text `Nova.Wpf.App.Views.Pages.EventDemo.EventDemoPage` | The `DataTemplate` is missing | Step 4 |
| `App.PlcLive` is null | Used before the start is complete, or in the XAML designer | `if (App.PlcLive == null) return;` |

### 39.11 Checklist

- [ ] All PLC names are constants at the top, with the type in a comment.
- [ ] Every `+=` on `App.PlcLive` or `App.Machine` has its `-=` in `Hidden`.
- [ ] `Follow` is disposed in `Hidden`.
- [ ] No PLC call on the UI thread, no control in `Task.Run`.
- [ ] Every event method that talks to the PLC catches its errors.
- [ ] No connection shows a reason and switches the buttons off.
- [ ] Input is checked before it is written.
- [ ] A command that can move the machine asks first, and was tested on a simulator first.

