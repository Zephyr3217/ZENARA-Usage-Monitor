# Run with Windows PowerShell 5.1 in STA mode after building manager/build.ps1.
# This creates fake workspaces, never starts Paper and never uses the operator's data.
param([switch]$RenderExamples,[switch]$RenderDial,[switch]$CheckWidgetWindow,[switch]$CheckTray)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('zenara-test-' + [guid]::NewGuid().ToString('N'))
$oldCodex = $env:CODEX_HOME
$oldPaper = $env:PAPER_CODEX_SWITCH_HOME
$env:CODEX_HOME = Join-Path $scratch 'codex'
$env:PAPER_CODEX_SWITCH_HOME = Join-Path $scratch 'paper'
$auth = Join-Path $env:CODEX_HOME 'auth.json'
$current = Join-Path $env:PAPER_CODEX_SWITCH_HOME 'current'
$guard = [Reflection.BindingFlags]'Instance,NonPublic,Public'
function Confirm-Condition($ok,$test) {
    if (-not $ok) {throw "Failed $test"}
    Write-Host "Pass  $test"
}
function Write-DemoIdentity($selection) {
    # The original claim is for the individual workspace. Desktop selects another.
    $claims = @{email='sample@example.invalid';'https://api.openai.com/auth'=@{chatgpt_account_id='private-demo'}}
    $bytes = [Text.Encoding]::UTF8.GetBytes(($claims | ConvertTo-Json -Compress))
    $data = [Convert]::ToBase64String($bytes).TrimEnd('=').Replace('/','_').Replace('+','-')
    $file = @{tokens=@{account_id=$selection;id_token="demo.$data.demo"}} | ConvertTo-Json -Compress
    [IO.File]::WriteAllText($auth,$file)
}
function New-DemoRow($name,$email,$workspace,$plan,$five,$week) {
    $now=[DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
    $entry=Join-Path $env:PAPER_CODEX_SWITCH_HOME "profiles\$name"
    $null=[IO.Directory]::CreateDirectory($entry)
    [IO.File]::WriteAllText((Join-Path $entry 'auth.json'),'{}')
    return @{
        alias=$name;is_current=($name -eq 'North')
        account=@{email=$email;account_id=$workspace;plan=$plan;subscription_until=$now+1710000}
        usage=@{primary=@{label='5h';used_percent=$five;resets_at=$now+8900}
                secondary=@{label='7d';used_percent=$week;resets_at=$now+289000}
                reset_credits_available_count=0;fetched_at=[DateTime]::UtcNow.ToString('o')}
    }
}
function Get-ManagerValue($key) {return ,$type.GetField($key,$guard).GetValue($manager)}
function Invoke-ManagerMethod($name,$values=@()) {$type.GetMethod($name,$guard).Invoke($manager,$values)}
function Set-DemoAccounts($rows) {
    $json=ConvertTo-Json -InputObject @{profiles=$rows} -Depth 8 -Compress
    $parsed=$asm.GetType('Paper.Data').GetMethod('Parse').Invoke($null,@([string]$json))
    Invoke-ManagerMethod 'ApplyAccounts' @($parsed)
}
function Save-Example($view,$w,$h,$file){
    $view.Measure([Windows.Size]::new($w,$h))
    $view.Arrange([Windows.Rect]::new(0,0,$w,$h))
    $view.UpdateLayout()
    $bitmap=[Windows.Media.Imaging.RenderTargetBitmap]::new($w,$h,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($view)
    $encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream=[IO.File]::Create((Join-Path $root "docs\$file"))
    try {$encoder.Save($stream)}finally{$stream.Dispose()}
}
try {
    $null=[IO.Directory]::CreateDirectory($env:CODEX_HOME)
    $null=[IO.Directory]::CreateDirectory($env:PAPER_CODEX_SWITCH_HOME)
    Add-Type -AssemblyName PresentationCore,PresentationFramework,WindowsBase,System.Xaml
    $asm=[Reflection.Assembly]::LoadFrom((Join-Path $root 'manager\ZenaraUsageMonitor.exe'))
    $app=[Windows.Application]::new()
    $app.Resources=[Windows.Markup.XamlReader]::Load($asm.GetManifestResourceStream('Theme.xaml'))
    $manager=[Paper.Manager]::new()
    $type=$manager.GetType()
    $rows=@(
        New-DemoRow 'Atlas' 'sample@example.invalid' 'team-demo' 'team' 41 26
        New-DemoRow 'Birch' 'second@example.invalid' 'team-demo' 'team' 78 11
        New-DemoRow 'Coral' 'third@example.invalid' 'other-demo' 'team' 9 33
        New-DemoRow 'Evergreen' 'fourth@example.invalid' 'other-demo' 'team' 0 7
        New-DemoRow 'North' 'sample@example.invalid' 'private-demo' 'plus' 96 58
        New-DemoRow 'Ridge' 'sixth@example.invalid' 'other-demo' 'team' 22 14
    )
    [IO.File]::WriteAllText($current,'North')
    Write-DemoIdentity 'team-demo'
    $original=[IO.File]::ReadAllText($auth)
    Set-DemoAccounts $rows
    Confirm-Condition ((Get-ManagerValue paperAlias) -eq 'Atlas' -and [IO.File]::ReadAllText($current) -ceq 'Atlas') 'same email across workspaces and multiple members of one workspace'
    Confirm-Condition ([IO.File]::ReadAllText($auth) -ceq $original) 'live sign-in unchanged'
    Confirm-Condition ((Invoke-ManagerMethod AutoArguments @($true)) -contains '--dry-run') 'preview requests dry run'
    $widgetType=$asm.GetType('Paper.Manager+UsageWidget')
    $widget=[Activator]::CreateInstance($widgetType,(,[Action]{}))
    function Get-WidgetField($name) {return ,$widgetType.GetField($name,$guard).GetValue($widget)}
    $sample=$type.GetProperty('Current',$guard).GetValue($manager,$null)
    $widget.Display($sample,$false)
    $canvas=Get-WidgetField canvas
    $dial=Get-WidgetField dial
    $idle=Get-WidgetField idle
    $collapse=$widgetType.GetMethod('SetCollapsed',$guard)
    if($RenderExamples){
        (Get-ManagerValue status).Text='6 saved accounts'
        Save-Example $manager.Content 1160 762 'accounts.png'
        Save-Example $canvas 337 155 'widget.png'
    }
    Confirm-Condition ($idle.Interval.TotalMilliseconds -eq 1500) 'idle grace period is 1.5 seconds'
    $collapse.Invoke($widget,@($true))
    Confirm-Condition ($canvas.Width -eq 64 -and $canvas.Height -eq 64 -and
        $dial.Visibility -eq 'Visible' -and (Get-WidgetField frame).Visibility -eq 'Collapsed') 'compact face hides the alias and bars'
    Confirm-Condition ($dial.GetType().GetField('five',$guard).GetValue($dial) -eq 59 -and
        $dial.GetType().GetField('week',$guard).GetValue($dial) -eq 74) 'both rings show remaining allowances'
    if($RenderDial -or $RenderExamples) {Save-Example $canvas 64 64 'dial.png'}
    $widget.Display($null,$false)
    Confirm-Condition ((Get-WidgetField collapsed) -and $dial.GetType().GetField('five',$guard).GetValue($dial) -eq -1) 'unknown usage stays distinct from zero without expanding'
    $sample.Five.Used=95
    $widget.Display($sample,$false)
    $glow=Get-WidgetField glow
    Confirm-Condition ((Get-WidgetField collapsed) -and $glow.HasAnimatedProperties -and
        $glow.CornerRadius.TopLeft -eq 32 -and $dial.GetType().GetField('five',$guard).GetValue($dial) -eq 5) '5% warning pulses on the ring without opening the panel'
    $widget.Display($sample,$true)
    Confirm-Condition (-not $glow.HasAnimatedProperties -and $dial.GetType().GetField('stale',$guard).GetValue($dial)) 'offline readings stop the warning'
    $sample.Five.Used=41
    $widget.Display($sample,$false)
    $widget.SetShrinkWhenIdle($false)
    Confirm-Condition ($canvas.Width -eq 337 -and $canvas.Height -eq 155 -and
        $dial.Visibility -eq 'Collapsed' -and (Get-WidgetField frame).Visibility -eq 'Visible') 'opting out restores the original panel'
    $widget.SetShrinkWhenIdle($true)
    $offset=$widgetType.GetMethod('Offset',[Reflection.BindingFlags]'Static,NonPublic')
    Confirm-Condition ($offset.Invoke($null,@(0,1920,337)) -eq 0 -and
        $offset.Invoke($null,@(1583,1920,337)) -eq 273 -and
        $offset.Invoke($null,@(925,1080,155)) -eq 91) 'dial stays inside the panel at screen edges'
    if($CheckWidgetWindow) {
        # Run the WPF dispatcher on an invisible test window with fictional readings.
        # No system input is sent and no user preference or position is written.
        function Wait-Widget([int]$milliseconds) {
            $frame=[Windows.Threading.DispatcherFrame]::new()
            $delay=[Windows.Threading.DispatcherTimer]::new()
            $delay.Interval=[TimeSpan]::FromMilliseconds($milliseconds)
            $delay.add_Tick({$delay.Stop();$frame.Continue=$false})
            $delay.Start()
            [Windows.Threading.Dispatcher]::PushFrame($frame)
        }
        function Get-WidgetBounds {
            $rectArgs=[object[]]@((Get-WidgetField handle),$null)
            $native=$widgetType.GetMethod('GetWindowRect',[Reflection.BindingFlags]'Static,NonPublic')
            if(-not $native.Invoke($null,$rectArgs)){throw 'No test window bounds'}
            return $rectArgs[1]
        }
        function Send-WidgetEvent($routedEvent) {
            $eventArgs=[Windows.Input.MouseEventArgs]::new([Windows.Input.Mouse]::PrimaryDevice,0)
            $eventArgs.RoutedEvent=$routedEvent
            $widget.RaiseEvent($eventArgs)
        }
        $widget.Opacity=0
        $widget.IsHitTestVisible=$false
        try {
            $widget.PlaceAndShow()
            Wait-Widget 250
            $full=Get-WidgetBounds
            Confirm-Condition ($idle.IsEnabled -and $full.R-$full.L -eq 337 -and $full.B-$full.T -eq 155) 'visible widget starts full-sized'
            Wait-Widget 1450
            $small=Get-WidgetBounds
            Confirm-Condition ((Get-WidgetField collapsed) -and $small.R-$small.L -eq 64 -and $small.B-$small.T -eq 64 -and
                $small.R -le $full.R -and $small.L -ge $full.L -and $small.T -ge $full.T -and $small.B -le $full.B) 'idle timer reduces actual window bounds'
            Send-WidgetEvent ([Windows.Input.Mouse]::MouseEnterEvent)
            Wait-Widget 150
            $again=Get-WidgetBounds
            Confirm-Condition (-not $idle.IsEnabled -and $full.L -eq $again.L -and $full.T -eq $again.T -and
                $full.R -eq $again.R -and $full.B -eq $again.B) 'pointer entry restores full panel in place'
            Send-WidgetEvent ([Windows.Input.Mouse]::MouseLeaveEvent)
            Wait-Widget 650
            Send-WidgetEvent ([Windows.Input.Mouse]::MouseEnterEvent)
            Wait-Widget 1050
            Confirm-Condition (-not (Get-WidgetField collapsed) -and -not $idle.IsEnabled) 'returning early cancels the idle timer'
            Send-WidgetEvent ([Windows.Input.Mouse]::MouseLeaveEvent)
            Wait-Widget 1700
            Confirm-Condition ((Get-WidgetField collapsed)) 'pointer exit triggers a new 1.5 second countdown'
            $widget.SetShrinkWhenIdle($false)
            Send-WidgetEvent ([Windows.Input.Mouse]::MouseLeaveEvent)
            Confirm-Condition (-not (Get-WidgetField collapsed) -and -not $idle.IsEnabled) 'shrink disabled keeps the full view'
            $widget.SetShrinkWhenIdle($true)
            $widget.Hide()
            Confirm-Condition (-not $idle.IsEnabled) 'hidden widget has no idle timer'
        } finally {$widget.Close()}
    }
    $type.GetField('watching',$guard).SetValue($manager,$true)
    Write-DemoIdentity 'private-demo'
    Invoke-ManagerMethod CheckWorkspaceChange
    Confirm-Condition ((Get-ManagerValue watching) -and [IO.File]::ReadAllText($current) -ceq 'North') 'monitor follows external account change without stopping'
    [IO.File]::WriteAllText($current,'Birch')
    $type.GetField('nextSync',$guard).SetValue($manager,[DateTime]::MinValue)
    Invoke-ManagerMethod CheckWorkspaceChange
    Confirm-Condition ([IO.File]::ReadAllText($current) -ceq 'North') 'external marker drift repaired'
    Write-DemoIdentity 'unregistered'
    Set-DemoAccounts $rows
    Invoke-ManagerMethod RunCheck @($false)
    Confirm-Condition ((Get-ManagerValue watching) -and [IO.File]::ReadAllText($current) -ceq 'North' -and !(Get-ManagerValue synced)) 'unmatched account leaves selection intact and monitoring armed'
    Write-DemoIdentity 'team-demo'
    Set-DemoAccounts ($rows+@($rows[0]))
    Confirm-Condition (!(Get-ManagerValue synced) -and [IO.File]::ReadAllText($current) -ceq 'North') 'duplicate identity never guessed'
    $locked=[IO.File]::Open((Join-Path $env:PAPER_CODEX_SWITCH_HOME 'launch.lock'),'OpenOrCreate','ReadWrite','None')
    try {Set-DemoAccounts $rows}finally{$locked.Dispose()}
    Confirm-Condition (!(Get-ManagerValue synced) -and [IO.File]::ReadAllText($current) -ceq 'North') 'launch lock respected'
    $type.GetField('nextSync',$guard).SetValue($manager,[DateTime]::MinValue)
    Invoke-ManagerMethod CheckWorkspaceChange
    Confirm-Condition ((Get-ManagerValue synced) -and [IO.File]::ReadAllText($current) -ceq 'Atlas') 'retry recovers after lock release'
    [IO.File]::WriteAllText($auth,'{}')
    Set-DemoAccounts $rows
    Confirm-Condition (!(Get-ManagerValue synced) -and [IO.File]::ReadAllText($current) -ceq 'Atlas') 'missing identity cannot replace the active marker'
    foreach($row in $rows) {
        $saved=Join-Path $env:PAPER_CODEX_SWITCH_HOME ("profiles\"+$row.alias+"\auth.json")
        if([IO.File]::ReadAllText($saved) -cne '{}'){throw 'Saved profile modified'}
    }
    Write-Host 'Pass  no saved credentials modified'
    $testVisibility=$type.GetMethod('WantsWidget',[Reflection.BindingFlags]'Static,NonPublic')
    Confirm-Condition ($testVisibility.Invoke($null,@($false,$true,$false,$false))) 'background widget appears'
    Confirm-Condition (-not $testVisibility.Invoke($null,@($false,$true,$true,$false))) 'widget hides on return'
    Confirm-Condition (-not $testVisibility.Invoke($null,@($false,$true,$false,$true))) 'dialog does not trigger the widget'
    Confirm-Condition (-not $testVisibility.Invoke($null,@($false,$false,$false,$false))) 'minimize-only preference'
    Confirm-Condition ($testVisibility.Invoke($null,@($true,$false,$false,$false))) 'minimizing always shows the widget'

    # Exercise the actual Windows shortcut writer in a temporary folder, never shell:startup.
    $startup=$asm.GetType('Paper.StartupShortcut')
    $flags=[Reflection.BindingFlags]'Static,NonPublic'
    $read=$startup.GetMethod('Enabled',$flags)
    $set=$startup.GetMethod('SetEnabled',$flags)
    $path=[IO.Path]::Combine($scratch,'Test Startup\ZENARA Usage Monitor.lnk')
    Confirm-Condition (-not $read.Invoke($null,@($path))) 'startup is opt-in'
    $set.Invoke($null,@($path,$true))
    $set.Invoke($null,@($path,$true))
    Confirm-Condition ($read.Invoke($null,@($path))) 'startup persists without duplicate shortcuts'
    $shell=New-Object -ComObject WScript.Shell
    $link=$shell.CreateShortcut($path)
    Confirm-Condition ($link.TargetPath -eq $asm.Location -and $link.Arguments -ceq '--start-minimized' -and
        $link.WindowStyle -eq 7) 'startup targets this build minimized without activation'
    $set.Invoke($null,@($path,$false))
    $set.Invoke($null,@($path,$false))
    Confirm-Condition (-not (Test-Path -LiteralPath $path)) 'turning off removes the startup shortcut'
    $link.Arguments=''
    $link.Save()
    $before=(Get-FileHash -LiteralPath $path).Hash
    foreach($value in $true,$false) {
        $blocked=$false
        try { $set.Invoke($null,@($path,$value)) } catch { $blocked=$_.Exception.GetBaseException() -is [IO.IOException] }
        Confirm-Condition ($blocked -and (Get-FileHash -LiteralPath $path).Hash -eq $before) "different launch mode protected when setting startup to $value"
    }
    $null=[Runtime.InteropServices.Marshal]::ReleaseComObject($link)
    $null=[Runtime.InteropServices.Marshal]::ReleaseComObject($shell)

    # Inspect an unregistered task definition. Never modify the user's scheduled tasks.
    $tasks=New-Object -ComObject Schedule.Service
    $tasks.Connect()
    $definition=$tasks.NewTask(0)
    $taskType=$asm.GetType('Paper.SignInTask')
    $taskType.GetMethod('Configure',$flags).Invoke($null,@($definition))
    $owns=$taskType.GetMethod('Owns',$flags)
    Confirm-Condition ($owns.Invoke($null,@($definition))) 'current-user sign-in definition recognized'
    Confirm-Condition ($definition.Principal.RunLevel -eq 0 -and $definition.Principal.LogonType -eq 3 -and
        $definition.Triggers.Item(1).Type -eq 9 -and $definition.Triggers.Item(1).Delay -eq 'PT5S' -and
        $definition.Actions.Item(1).Path -eq $asm.Location -and $definition.Actions.Item(1).Arguments -ceq '--start-minimized') 'interactive sign-in triggers widget mode with standard permissions'
    Confirm-Condition (-not $definition.Settings.Hidden -and -not $definition.Settings.DisallowStartIfOnBatteries -and
        -not $definition.Settings.StopIfGoingOnBatteries -and $definition.Settings.ExecutionTimeLimit -eq 'PT0S') 'visible sign-in task keeps running on battery'
    $definition.Actions.Item(1).Arguments=''
    Confirm-Condition (-not $owns.Invoke($null,@($definition))) 'unrelated task kept intact'
    $null=[Runtime.InteropServices.Marshal]::ReleaseComObject($definition)
    $null=[Runtime.InteropServices.Marshal]::ReleaseComObject($tasks)

    if($CheckTray){
        # This isolated manager never starts the backend or the app's periodic clock.
        $app.ShutdownMode=[Windows.ShutdownMode]::OnExplicitShutdown
        # The invisible test manager intentionally never takes focus. Disable background
        # floating so only an explicit close/minimize can start the widget in this test.
        $type.GetField('floatInBackground',$guard).SetValue($manager,$false)
        $manager.ShowActivated=$false
        $manager.ShowInTaskbar=$false
        $manager.Opacity=0
        $manager.IsHitTestVisible=$false
        $demoWidget=[Activator]::CreateInstance($widgetType,(,[Action]{}))
        $demoWidget.Opacity=0
        $demoWidget.IsHitTestVisible=$false
        $type.GetField('widget',$guard).SetValue($manager,$demoWidget)
        $type.GetField('watching',$guard).SetValue($manager,$true)
        $null=[Windows.Interop.WindowInteropHelper]::new($manager).EnsureHandle()
        function Flush-Events {
            $null=$app.Dispatcher.Invoke([Action]{},[Windows.Threading.DispatcherPriority]::ApplicationIdle)
        }
        try{
            Invoke-ManagerMethod SetupTray
            Confirm-Condition ((Get-ManagerValue tray).Visible) 'tray icon registered'
            Invoke-ManagerMethod Park @($true)
            Flush-Events
            Confirm-Condition (-not $manager.IsVisible -and $demoWidget.IsVisible) 'sign-in shows the widget without the main window'
            $modeField=$type.GetField('mode',$guard)
            $modeField.SetValue($manager,[Enum]::Parse($modeField.FieldType,'Manager'))
            $demoWidget.Hide()
            $manager.Show()
            Flush-Events
            Confirm-Condition ($manager.IsVisible -and -not $demoWidget.IsVisible) 'manager can open without a second floating window'
            $manager.Close()
            Flush-Events
            Confirm-Condition (-not $manager.IsVisible -and $demoWidget.IsVisible -and (Get-ManagerValue watching) -and
                (Get-ManagerValue mode).ToString() -eq 'Widget' -and -not (Get-ManagerValue closing)) 'X keeps the widget and monitor running'
            $menu=Get-ManagerValue trayMenu
            $menu.Items[2].PerformClick()
            Flush-Events
            Confirm-Condition (-not $demoWidget.IsVisible -and -not $manager.IsVisible) 'tray menu can hide the widget'
            $menu.Items[1].PerformClick()
            Flush-Events
            Confirm-Condition ($demoWidget.IsVisible -and -not $manager.IsVisible) 'tray menu can bring just the widget back'
            $type.GetField('watching',$guard).SetValue($manager,$false)
            $menu.Items[4].PerformClick()
            Flush-Events
            Confirm-Condition ((Get-ManagerValue closing) -and -not (Get-ManagerValue tray) -and -not $demoWidget.IsVisible) 'Exit disposes tray icon and widget'
        } finally {
            Invoke-ManagerMethod DisposeTray
        }
    }
} finally {
    $env:CODEX_HOME=$oldCodex
    $env:PAPER_CODEX_SWITCH_HOME=$oldPaper
    if((Split-Path $scratch -Leaf) -match '^zenara-test-[0-9a-f]{32}$' -and
       (Split-Path $scratch -Parent) -eq ([IO.Path]::GetTempPath().TrimEnd('\')) -and
       (Test-Path -LiteralPath $scratch)) {
        Remove-Item -LiteralPath $scratch -Recurse -Force
    }
}
