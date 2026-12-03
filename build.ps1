# Genera dist\Lifeboat-<version>-windows.exe (un solo archivo, sin instalar nada)
# Uso: clic derecho > Ejecutar con PowerShell  (necesita el SDK de .NET 10 solo para compilar)
$ErrorActionPreference = 'Stop'
$raiz = $PSScriptRoot

# 1. Pruebas
dotnet test (Join-Path $raiz 'tests\Lifeboat.Pruebas\Lifeboat.Pruebas.csproj')
if ($LASTEXITCODE -ne 0) { throw 'Las pruebas han fallado' }

# 2. Publicar el .exe autocontenido
$proyecto = Join-Path $raiz 'src\Lifeboat\Lifeboat.csproj'
$salida = Join-Path $raiz 'dist\publish'
if (Test-Path $salida) { Remove-Item $salida -Recurse -Force }
dotnet publish $proyecto -c Release -o $salida
if ($LASTEXITCODE -ne 0) { throw 'La compilacion ha fallado' }

# 3. Copiar con la version en el nombre
[xml]$csproj = Get-Content $proyecto
$version = $csproj.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$exe = Join-Path $raiz "dist\Lifeboat-$version-windows.exe"
Copy-Item (Join-Path $salida 'Lifeboat.exe') $exe -Force
Write-Host "Listo: $exe"
