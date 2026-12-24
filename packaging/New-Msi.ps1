# Windows PowerShell / PowerShell on Windows. Uses only Windows Installer and MakeCab.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Payload,
    [Parameter(Mandatory)][string]$Output,
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version
)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $Payload).Path.TrimEnd('\')
$staging=Join-Path (Split-Path $root) ([guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $staging | Out-Null
if (!(Test-Path -LiteralPath "$root\DockWM.App.exe")) { throw 'Application missing' }
$upgrade='{BD8E1DEC-A7B4-49DF-BD11-E67F85D70446}'
function Get-DockGuid([string]$Name) {
    $sha=[Security.Cryptography.SHA256]::Create()
    try { $bytes=$sha.ComputeHash([Text.Encoding]::UTF8.GetBytes("$upgrade/$Name")) }
    finally { $sha.Dispose() }
    return ([guid]::new([byte[]]$bytes[0..15])).ToString('B').ToUpperInvariant()
}
$product=Get-DockGuid "win-x64/$Version"
$wi=New-Object -ComObject WindowsInstaller.Installer
$database=$wi.OpenDatabase("$staging\setup.msi",3)
$summary=$database.SummaryInformation(20)
$summary.Property(1)=1252
$summary.Property(2)='Installation Database'
$summary.Property(3)='DockWM'
$summary.Property(4)='Benjamin Dufour'
$summary.Property(7)='x64;1033'
$summary.Property(9)=[guid]::NewGuid().ToString('B').ToUpperInvariant()
$summary.Property(14)=500
$summary.Property(15)=10
$summary.Persist()
$views=@{}
function New-DockTable([string]$Name,[string]$Definition,[string]$Key) {
    $fields=$Definition.Split(',')
    $tick=[char]96
    $cols=foreach($f in $fields){$c,$t=$f.Trim() -split ' ',2; "$tick$c$tick $t"}
    $keys=foreach($k in $Key.Split(',')){"$tick$k$tick"}
    $sql="CREATE TABLE $tick$Name$tick ("+($cols -join ',')+' PRIMARY KEY '+($keys -join ',')+')'
    $view=$database.OpenView($sql)
    $view.Execute()
    $view.Close()
    $view=$database.OpenView("SELECT * FROM $tick$Name$tick")
    $view.Execute()
    $views[$Name]=$view
}
function Add-DockRow([string]$Name,[object[]]$Values){
    $record=$wi.CreateRecord($Values.Count)
    for($i=0;$i -lt $Values.Count;$i++){
        $v=$Values[$i]
        if($null -eq $v){ continue }
        if($v -is [int]){ $record.IntegerData($i+1)=$v }
        else { $record.StringData($i+1)=[string]$v }
    }
    try { $views[$Name].Modify(1,$record) }
    catch { throw "Cannot insert $Name row $Values. $_" }
}
New-DockTable Property 'Property CHAR(72) NOT NULL,Value CHAR(0) NOT NULL LOCALIZABLE' Property
New-DockTable Directory 'Directory CHAR(72) NOT NULL,Directory_Parent CHAR(72),DefaultDir CHAR(255) NOT NULL LOCALIZABLE' Directory
New-DockTable Feature 'Feature CHAR(38) NOT NULL,Feature_Parent CHAR(38),Title CHAR(64) LOCALIZABLE,Description CHAR(255) LOCALIZABLE,Display SHORT,Level SHORT NOT NULL,Directory_ CHAR(72),Attributes SHORT NOT NULL' Feature
New-DockTable Component 'Component CHAR(72) NOT NULL,ComponentId CHAR(38),Directory_ CHAR(72) NOT NULL,Attributes SHORT NOT NULL,Condition CHAR(255),KeyPath CHAR(72)' Component
New-DockTable FeatureComponents 'Feature_ CHAR(38) NOT NULL,Component_ CHAR(72) NOT NULL' 'Feature_,Component_'
New-DockTable File 'File CHAR(72) NOT NULL,Component_ CHAR(72) NOT NULL,FileName CHAR(255) NOT NULL LOCALIZABLE,FileSize LONG NOT NULL,Version CHAR(72),Language CHAR(20),Attributes SHORT,Sequence SHORT NOT NULL' File
New-DockTable Media 'DiskId SHORT NOT NULL,LastSequence SHORT NOT NULL,DiskPrompt CHAR(64) LOCALIZABLE,Cabinet CHAR(255),VolumeLabel CHAR(32),Source CHAR(72)' DiskId
New-DockTable Registry 'Registry CHAR(72) NOT NULL,Root SHORT NOT NULL,Key CHAR(255) NOT NULL LOCALIZABLE,Name CHAR(255) LOCALIZABLE,Value CHAR(0) LOCALIZABLE,Component_ CHAR(72) NOT NULL' Registry
New-DockTable Shortcut 'Shortcut CHAR(72) NOT NULL,Directory_ CHAR(72) NOT NULL,Name CHAR(128) NOT NULL LOCALIZABLE,Component_ CHAR(72) NOT NULL,Target CHAR(72) NOT NULL,Arguments CHAR(255),Description CHAR(255) LOCALIZABLE,Hotkey SHORT,Icon_ CHAR(72),IconIndex SHORT,ShowCmd SHORT,WkDir CHAR(72)' Shortcut
New-DockTable RemoveFile 'FileKey CHAR(72) NOT NULL,Component_ CHAR(72) NOT NULL,FileName CHAR(255) LOCALIZABLE,DirProperty CHAR(72) NOT NULL,InstallMode SHORT NOT NULL' FileKey
New-DockTable Upgrade 'UpgradeCode CHAR(38) NOT NULL,VersionMin CHAR(20),VersionMax CHAR(20),Language CHAR(255),Attributes LONG NOT NULL,Remove CHAR(255),ActionProperty CHAR(72) NOT NULL' 'UpgradeCode,VersionMin,VersionMax,Language,Attributes'
New-DockTable LaunchCondition 'Condition CHAR(255) NOT NULL,Description CHAR(255) NOT NULL LOCALIZABLE' Condition
New-DockTable CustomAction 'Action CHAR(72) NOT NULL,Type SHORT NOT NULL,Source CHAR(72),Target CHAR(255)' Action
foreach($sequence in 'InstallExecuteSequence','InstallUISequence','AdminExecuteSequence','AdminUISequence'){
    New-DockTable $sequence 'Action CHAR(72) NOT NULL,Condition CHAR(255),Sequence SHORT' Action
}
New-DockTable MsiShortcutProperty 'MsiShortcutProperty CHAR(72) NOT NULL,Shortcut_ CHAR(72) NOT NULL,PropertyKey CHAR(255) NOT NULL,PropVariantValue CHAR(255) NOT NULL' MsiShortcutProperty
New-DockTable Icon 'Name CHAR(72) NOT NULL,Data OBJECT NOT NULL' Name
$icon=$wi.CreateRecord(2)
$icon.StringData(1)='DockWM.ico'
$icon.SetStream(2,(Resolve-Path "$PSScriptRoot\..\src\DockWM.App\DockWM.ico").Path)
$views.Icon.Modify(1,$icon)
$props=@{
    ARPPRODUCTICON='DockWM.ico'
    ProductName='DockWM';Manufacturer='Benjamin Dufour';ProductVersion=$Version
    ProductCode=$product;UpgradeCode=$upgrade;ProductLanguage='1033'
    ARPURLINFOABOUT='https://github.com/benjamindufourdargos/dockwm'
    ARPHELPLINK='https://github.com/benjamindufourdargos/dockwm/issues'
    LIMITUI='1';ARPNOMODIFY='1';INSTALLLEVEL='1';LAUNCH='1';AUTOSTART='1'
    SecureCustomProperties='PREVIOUSVERSION;NEWERVERSION;LAUNCH;AUTOSTART'
}
foreach($entry in $props.GetEnumerator()){Add-DockRow Property @($entry.Key,$entry.Value)}
Add-DockRow Upgrade @($upgrade,'0.0.0',$Version,$null,257,$null,'PREVIOUSVERSION')
Add-DockRow Upgrade @($upgrade,$Version,$null,$null,2,$null,'NEWERVERSION')
Add-DockRow LaunchCondition @('Installed OR NOT NEWERVERSION','A newer version of DockWM is already installed.')
Add-DockRow LaunchCondition @('Installed OR VersionNT64','DockWM requires 64-bit Windows.')
Add-DockRow LaunchCondition @('Installed OR NOT ALLUSERS','Install DockWM for the current user only.')
Add-DockRow Directory @('TARGETDIR',$null,'SourceDir')
Add-DockRow Directory @('LocalAppDataFolder','TARGETDIR','.')
Add-DockRow Directory @('ProgramMenuFolder','TARGETDIR','.')
Add-DockRow Directory @('StartupFolder','TARGETDIR','.')
Add-DockRow Directory @('Programs','LocalAppDataFolder','Programs')
Add-DockRow Directory @('INSTALLDIR','Programs','DockWM')
Add-DockRow Feature @('Main',$null,'DockWM',$null,1,1,'INSTALLDIR',0)
function New-DockComponent($id,$dir,$relative,$condition){
    Add-DockRow Component @($id,(Get-DockGuid $relative),$dir,260,$condition,$id)
    Add-DockRow FeatureComponents @('Main',$id)
    Add-DockRow Registry @($id,1,'Software\BenjaminDufour\DockWM\Components',$id,$Version,$id)
}
$dirs=@{'.'='INSTALLDIR'}
$folders=@(Get-ChildItem -LiteralPath $root -Directory -Recurse | Sort-Object FullName)
foreach($folder in $folders){
    $relative=$folder.FullName.Substring($root.Length+1)
    $parent=Split-Path $relative -Parent
    if(!$parent){$parent='.'}
    $name='D'+$dirs.Count
    $dirs[$relative]=$name
    Add-DockRow Directory @($name,$dirs[$parent],("DIR"+$dirs.Count+"|"+$folder.Name))
}
$ddf=[Collections.Generic.List[string]]::new()
@('.OPTION EXPLICIT','.Set CabinetNameTemplate=app.cab','.Set DiskDirectoryTemplate=.','.Set CompressionType=LZX','.Set CompressionMemory=18','.Set MaxDiskSize=0','.Set MaxCabinetSize=0','.Set Cabinet=on','.Set Compress=on') | ForEach-Object {$ddf.Add($_)}
$components=@{}
$n=0
foreach($file in (Get-ChildItem -LiteralPath $root -File -Recurse | Sort-Object FullName)){
    $n++
    $relative=$file.FullName.Substring($root.Length+1)
    $parent=Split-Path $relative -Parent
    if(!$parent){$parent='.'}
    $dir=$dirs[$parent]
    $id="F$n"
    if($relative -eq 'DockWM.App.exe'){$id='DockWMExe'}
    $component="C$dir"
    if(!$components.ContainsKey($dir)){
        New-DockComponent $component $dir "folder/$parent" $null
        Add-DockRow RemoveFile @("Clean$dir",$component,$null,$dir,2)
        $components[$dir]=$true
    }
    Add-DockRow File @($id,$component,("DW$n|"+$file.Name),[int]$file.Length,$null,$null,512,$n)
    $ddf.Add(('"{0}" {1}' -f ("..\"+(Split-Path $root -Leaf)+"\"+$relative),$id))
}
New-DockComponent 'StartupShortcut' 'INSTALLDIR' 'startup' 'AUTOSTART="1"'
foreach($dest in 'ProgramMenuFolder','StartupFolder'){
    $owner=if($dest -eq 'StartupFolder'){'StartupShortcut'}else{'CINSTALLDIR'}
    Add-DockRow Shortcut @("Shortcut$dest",$dest,'DockWM',$owner,'[#DockWMExe]',$null,'DockWM - Shift + drag to dock a window',$null,$null,$null,1,'INSTALLDIR')
}
# Windows associates unpackaged toasts with this Start menu shortcut.
Add-DockRow MsiShortcutProperty @('AppId','ShortcutProgramMenuFolder','System.AppUserModel.ID','BenjaminDufour.DockWM')
Add-DockRow MsiShortcutProperty @('ToastId','ShortcutProgramMenuFolder','System.AppUserModel.ToastActivatorCLSID','{DAF50B9C-D9B6-493B-9B9D-A00AD501FC72}')
$protocol='Software\Classes\dockwm-update'
Add-DockRow Registry @('UpdateUri',1,$protocol,$null,'URL:DockWM update','CINSTALLDIR')
Add-DockRow Registry @('UpdateScheme',1,$protocol,'URL Protocol','DockWM','CINSTALLDIR')
Add-DockRow Registry @('UpdateAction',1,"$protocol\shell\open\command",$null,'"[#DockWMExe]" --update-action "%1"','CINSTALLDIR')
Add-DockRow Media @(1,$n,$null,'#app.cab',$null,$null)
Add-DockRow CustomAction @('LaunchDockWM',210,'DockWMExe',$null)
$actions=[ordered]@{
    FindRelatedProducts=25;LaunchConditions=100;CostInitialize=800;FileCost=900;CostFinalize=1000;
    InstallValidate=1400;InstallInitialize=1500;RemoveExistingProducts=1510;ProcessComponents=1600
    UnpublishFeatures=1800;RemoveRegistryValues=2600;RemoveShortcuts=3200;RemoveFiles=3500
    InstallFiles=4000;CreateShortcuts=4500;WriteRegistryValues=5000;RegisterUser=6000;RegisterProduct=6100
    PublishFeatures=6300;PublishProduct=6400;InstallFinalize=6600
}
foreach($entry in $actions.GetEnumerator()){
    Add-DockRow InstallExecuteSequence @($entry.Key,$null,$entry.Value)
    if($entry.Value -le 1000){Add-DockRow InstallUISequence @($entry.Key,$null,$entry.Value)}
    if($entry.Key -in 'CostInitialize','FileCost','CostFinalize','InstallValidate','InstallInitialize','InstallFiles','InstallFinalize'){
        Add-DockRow AdminExecuteSequence @($entry.Key,$null,$entry.Value)
    }
}
Add-DockRow InstallExecuteSequence @('LaunchDockWM','NOT Installed AND NOT REMOVE AND LAUNCH="1"',6700)
Add-DockRow InstallUISequence @('ExecuteAction',$null,1300)
Add-DockRow AdminUISequence @('ExecuteAction',$null,1300)
Add-DockRow AdminExecuteSequence @('InstallAdminPackage',$null,3900)
foreach($view in $views.Values){if($view){$view.Close()}}
Push-Location $staging
try{
    $ddf | Set-Content app.ddf -Encoding ascii
    makecab.exe /V1 /F app.ddf | Out-Null
    if($LASTEXITCODE -ne 0){throw 'Cabinet build failed.'}
    $stream=$database.OpenView('INSERT INTO _Streams (Name, Data) VALUES (?, ?)')
    $r=$wi.CreateRecord(2)
    $r.StringData(1)='app.cab'
    $r.SetStream(2,"$staging\app.cab")
    $stream.Execute($r)
    $stream.Close()
    $database.Commit()
    Copy-Item -LiteralPath "$staging\setup.msi" -Destination $Output -Force
} finally {Pop-Location}
