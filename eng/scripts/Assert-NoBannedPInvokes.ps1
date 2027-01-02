#Requires -Version 7.0
<#
.SYNOPSIS
Fails if a NuGet package ships an assembly that imports a banned C function with P/Invoke.

.DESCRIPTION
Reads the managed assemblies in the NuGet packages under -Path and compares the entry point of every P/Invoke
declaration with the names in eng/BannedCApis.txt, which also says where that list comes from. The P/Invokes
of [LibraryImport] methods are found too, because the source generator turns them into [DllImport] code.

The packages are scanned because they hold what ships: the implementation assembly of every target framework.
A unit test run sees only one target framework, so it misses the P/Invokes in the Windows and Apple assemblies.
The packages that the Windows pack job creates have all of them. Reference assemblies (ref/) are skipped,
because they leave out internal members and most P/Invokes are internal. Test assemblies aren't scanned, because
they aren't in a package. Assemblies that a package bundles from elsewhere, such as SkiaSharp in
Microsoft.Maui.Resizetizer, are scanned.

Names are compared without regard to case, and a trailing A or W is ignored. Windows picks the ANSI (A) or
wide (W) version of a function by that suffix, so a ban on lstrlen also covers lstrlenA and lstrlenW.

Known limit: the script reads P/Invoke declarations. It doesn't see calls through function pointers, or
functions looked up at run time with NativeLibrary.GetExport, GetProcAddress or dlsym. It doesn't read
native binaries either.

The script also fails when it finds no package, no managed assembly or no P/Invoke at all, or when it can't
read an assembly. Otherwise a scan that read nothing would pass.

.EXAMPLE
./eng/scripts/Assert-NoBannedPInvokes.ps1 -Path artifacts/packages/Release/Shipping
#>
[CmdletBinding()]
param (
    # NuGet packages, or directories to search for them. Symbol packages (*.symbols.nupkg) found in a
    # directory are skipped, because they contain the same assemblies as the main package.
    [Parameter(Mandatory)]
    [string[]] $Path,

    # The banned C functions, one per line.
    [string] $BannedList = (Join-Path $PSScriptRoot '../BannedCApis.txt')
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Add-Type -AssemblyName System.IO.Compression.FileSystem, System.Reflection.Metadata

$banned = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
foreach ($line in Get-Content -LiteralPath $BannedList) {
    $name = $line.Trim()
    if ($name -and -not $name.StartsWith('#')) {
        $null = $banned.Add($name)
    }
}
if ($banned.Count -eq 0) {
    throw "'$BannedList' doesn't list any function."
}

$packages = @(foreach ($item in $Path) {
    if (Test-Path -LiteralPath $item -PathType Container) {
        Get-ChildItem -LiteralPath $item -Filter '*.nupkg' -File -Recurse | Where-Object Name -NotLike '*.symbols.nupkg'
    }
    elseif (Test-Path -LiteralPath $item -PathType Leaf) {
        Get-Item -LiteralPath $item
    }
    else {
        throw "'$item' doesn't exist."
    }
})
if ($packages.Count -eq 0) {
    throw "No NuGet packages found in '$($Path -join "', '")'."
}

function Test-BannedEntryPoint ([string] $EntryPoint) {
    if ($banned.Contains($EntryPoint)) {
        return $true
    }

    return $EntryPoint -match '[aw]$' -and $banned.Contains($EntryPoint.Substring(0, $EntryPoint.Length - 1))
}

function Get-TypeName ($Reader, $Handle) {
    $type = $Reader.GetTypeDefinition($Handle)
    $name = $Reader.GetString($type.Name)
    $declaringType = $type.GetDeclaringType()
    if (-not $declaringType.IsNil) {
        return "$(Get-TypeName $Reader $declaringType)+$name"
    }

    $namespace = $Reader.GetString($type.Namespace)
    return $namespace ? "$namespace.$name" : $name
}

$pinvokeImpl = [System.Reflection.MethodAttributes]::PinvokeImpl
$assemblyCount = 0
$nativeCount = 0
$pinvokeCount = 0
$violations = [System.Collections.Generic.List[string]]::new()

foreach ($package in $packages) {
    $zip = [System.IO.Compression.ZipFile]::OpenRead($package.FullName)
    try {
        # A damaged package makes this getter throw, and PowerShell turns that exception into $null.
        $entries = $zip.Entries
        if ($null -eq $entries) {
            throw "Can't read the entries of '$($package.Name)'."
        }

        foreach ($entry in $entries) {
            $file = $entry.FullName
            # Only implementation assemblies matter: skip other files and reference assemblies.
            if ($file -notmatch '\.(dll|exe)$' -or $file.StartsWith('ref/', 'OrdinalIgnoreCase')) {
                continue
            }

            try {
                # PEReader needs a seekable stream, and a package entry isn't one.
                $image = [System.IO.MemoryStream]::new()
                $source = $entry.Open()
                try {
                    $source.CopyTo($image)
                }
                finally {
                    $source.Dispose()
                }

                $image.Position = 0
                $pe = [System.Reflection.PortableExecutable.PEReader]::new($image)
                try {
                    # A file that isn't a PE image makes this getter throw, and PowerShell turns that exception into $null.
                    $headers = $pe.PEHeaders
                    if ($null -eq $headers) {
                        throw 'The file is not a PE image.'
                    }

                    # A native binary is a valid PE image without a CLI header.
                    if ($null -eq $headers.CorHeader) {
                        $nativeCount++
                        continue
                    }

                    $assemblyCount++
                    $reader = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
                    foreach ($handle in $reader.MethodDefinitions) {
                        $method = $reader.GetMethodDefinition($handle)
                        if (($method.Attributes -band $pinvokeImpl) -eq 0) {
                            continue
                        }

                        $pinvokeCount++
                        $import = $method.GetImport()
                        $entryPoint = $reader.GetString($import.Name)
                        if (Test-BannedEntryPoint $entryPoint) {
                            $declaringType = $method.GetDeclaringType()
                            $typeName = Get-TypeName $reader $declaringType
                            $methodName = $reader.GetString($method.Name)
                            $library = $reader.GetString($reader.GetModuleReference($import.Module).Name)
                            $violations.Add("Banned C function: assembly '$file' in '$($package.Name)', type '$typeName', method '$methodName', entry point '$entryPoint' in '$library'")
                        }
                    }
                }
                finally {
                    $pe.Dispose()
                }
            }
            catch {
                throw "Can't read '$file' in '$($package.Name)': $($_.Exception.Message)"
            }
        }
    }
    finally {
        $zip.Dispose()
    }
}

if ($assemblyCount -eq 0) {
    throw "Found no managed assembly in $($packages.Count) package(s)."
}
if ($pinvokeCount -eq 0) {
    throw "Found no P/Invoke declaration in $assemblyCount assemblies. .NET MAUI ships some, such as the user32 imports in its Windows assemblies, so either the script doesn't read the assemblies correctly or the packages are incomplete."
}
if ($violations.Count -gt 0) {
    # Write the details as plain lines, because PowerShell wraps the text of an exception.
    $violations | ForEach-Object { Write-Host $_ }
    throw "Found $($violations.Count) P/Invoke declaration(s) that import a banned C function, listed above. Use a managed alternative. '$BannedList' lists the banned functions and says where the list comes from."
}

Write-Host "Checked $assemblyCount managed assemblies in $($packages.Count) package(s) ($nativeCount native binaries skipped). Found $pinvokeCount P/Invoke declarations, and none imports a banned C function."
