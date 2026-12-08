<#
.SYNOPSIS
Spec 908 WR1, PR #29 R1: the folder run.ps1 keeps its privileged state and outputs in when it runs as SYSTEM (session
0). A repository-relative folder inherits whatever its parents grant (on a Dev Box, Authenticated Users may modify under
C:\) and may carry an older run's grant, so SYSTEM writes only under %ProgramData%\ReactorDeviceTests\<run>, with an
explicit, non-inherited ACL: SYSTEM and Administrators, full control, nobody else. The ACL is checked before every
privileged write; a folder that isn't private stops the run.
#>

$script:SystemSid = [Security.Principal.SecurityIdentifier]::new([Security.Principal.WellKnownSidType]::LocalSystemSid, $null)
$script:AdminsSid = [Security.Principal.SecurityIdentifier]::new([Security.Principal.WellKnownSidType]::BuiltinAdministratorsSid, $null)

# The ACL: protected from inheritance, SYSTEM and Administrators full control (this folder, subfolders and files), plus
# $Writer (a user's drop folder) with modify when given.
function New-RestrictedAcl([string]$Writer) {
    $acl = [Security.AccessControl.DirectorySecurity]::new()
    # Owned by Administrators whoever creates it (SYSTEM, or an elevated administrator in the tests).
    $acl.SetOwner($script:AdminsSid)
    $acl.SetAccessRuleProtection($true, $false)
    $inherit = [Security.AccessControl.InheritanceFlags]'ContainerInherit, ObjectInherit'
    $none = [Security.AccessControl.PropagationFlags]::None
    $allow = [Security.AccessControl.AccessControlType]::Allow
    foreach ($sid in $script:SystemSid, $script:AdminsSid) {
        $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($sid, 'FullControl', $inherit, $none, $allow))
    }
    if ($Writer) {
        $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new([Security.Principal.NTAccount]::new($Writer), 'Modify', $inherit, $none, $allow))
    }
    $acl
}

# Creates $Path fresh (an existing folder or link there is removed first) with the restricted ACL.
function New-PrivateDirectory([string]$Path, [string]$Writer) {
    if (Test-Path -LiteralPath $Path) { Remove-Item -LiteralPath $Path -Recurse -Force }
    $dir = New-Item -ItemType Directory -Path $Path -Force
    # Set-Acl, not DirectoryInfo.SetAccessControl: on .NET that is an extension method PowerShell doesn't see.
    Set-Acl -LiteralPath $dir.FullName -AclObject (New-RestrictedAcl $Writer)
    if (-not (Test-PrivateDirectory $Path -Writer $Writer)) { throw "The folder $Path didn't take its restricted ACL." }
    $dir.FullName
}

# Whether $Path is a real folder (no link), its ACL protected from inheritance, owned by SYSTEM or Administrators, and
# granting only SYSTEM and Administrators (and $Writer, when given). Returns $false, with the reason in -Why, otherwise.
function Test-PrivateDirectory([string]$Path, [string]$Writer, [ref]$Why) {
    $reason = $null
    $item = Get-Item -LiteralPath $Path -Force -ErrorAction SilentlyContinue
    if (-not $item -or -not $item.PSIsContainer) { $reason = 'not a folder' }
    elseif ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { $reason = 'a link' }
    else {
        $acl = Get-Acl -LiteralPath $item.FullName
        $owner = $acl.GetOwner([Security.Principal.SecurityIdentifier])
        $writerSid = if ($Writer) { [Security.Principal.NTAccount]::new($Writer).Translate([Security.Principal.SecurityIdentifier]) } else { $null }
        if (-not $acl.AreAccessRulesProtected) { $reason = 'inherits its parent''s ACL' }
        elseif ($owner -ne $script:SystemSid -and $owner -ne $script:AdminsSid) { $reason = "owned by $owner" }
        else {
            foreach ($rule in $acl.GetAccessRules($true, $true, [Security.Principal.SecurityIdentifier])) {
                if ($rule.IsInherited) { $reason = "an inherited rule for $($rule.IdentityReference)"; break }
                $sid = $rule.IdentityReference
                if ($sid -eq $script:SystemSid -or $sid -eq $script:AdminsSid) { continue }
                if ($writerSid -and $sid -eq $writerSid) { continue }
                $reason = "grants $sid ($($rule.FileSystemRights))"; break
            }
        }
    }
    if ($Why) { $Why.Value = $reason }
    $null -eq $reason
}

# Throws unless $Path is private (run.ps1 calls it before each privileged write).
function Assert-PrivateDirectory([string]$Path) {
    $why = $null
    if (-not (Test-PrivateDirectory $Path -Why ([ref]$why))) { throw "Refusing to write to $Path as SYSTEM: it isn't private ($why)." }
}
