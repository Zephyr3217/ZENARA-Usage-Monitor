# Run with Windows PowerShell 5.1 in STA mode after building manager/build.ps1.
# This creates fake workspaces, never starts Paper and never uses the operator's data.
param([switch]$RenderExamples)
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
    if($RenderExamples){
        (Get-ManagerValue status).Text='6 saved accounts'
        Save-Example $manager.Content 1160 762 'accounts.png'
        $widgetType=$asm.GetType('Paper.Manager+UsageWidget')
        $widget=[Activator]::CreateInstance($widgetType,(,[Action]{}))
        $widget.Display($type.GetProperty('Current',$guard).GetValue($manager,$null),$false)
        Save-Example ($widgetType.GetField('canvas',$guard).GetValue($widget)) 337 155 'widget.png'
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
} finally {
    $env:CODEX_HOME=$oldCodex
    $env:PAPER_CODEX_SWITCH_HOME=$oldPaper
    if((Split-Path $scratch -Leaf) -match '^zenara-test-[0-9a-f]{32}$' -and
       (Split-Path $scratch -Parent) -eq ([IO.Path]::GetTempPath().TrimEnd('\')) -and
       (Test-Path -LiteralPath $scratch)) {
        Remove-Item -LiteralPath $scratch -Recurse -Force
    }
}
