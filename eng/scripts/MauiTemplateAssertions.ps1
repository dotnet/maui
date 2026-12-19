function Assert-MauiTemplatePackageVersions {
    param(
        [Parameter(Mandatory)] [string] $Project,
        [Parameter(Mandatory)] [string] $PackageVersion,
        [string[]] $PackageIds = @('Microsoft.Maui.Controls')
    )

    [xml] $projectXml = Get-Content -LiteralPath $Project -Raw
    if ($projectXml.SelectSingleNode('/Project/PropertyGroup/MauiVersion')) {
        throw "The generated project $Project defines MauiVersion."
    }

    foreach ($packageId in $PackageIds) {
        $references = $projectXml.SelectNodes("/Project/ItemGroup/PackageReference[@Include='$packageId']")
        if ($references.Count -ne 1 -or $references[0].GetAttribute('Version') -cne $PackageVersion) {
            throw "Expected one $packageId reference with literal version $PackageVersion in $Project."
        }
    }
}
