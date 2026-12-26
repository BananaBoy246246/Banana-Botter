# Builds BotEngine.exe (net8) and packages it as BotEngine.zip for the menu server.
# Requires the .NET 8 SDK. Run from this folder.
dotnet publish .\engine\BotEngine.csproj -c Release -r win-x64 --self-contained false -o .\publish
if (Test-Path .\publish\BotEngine.zip) { Remove-Item .\publish\BotEngine.zip }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory("$PWD\publish", "$PWD\BotEngine.zip", [System.IO.Compression.CompressionLevel]::Optimal, $false)
Write-Host "Built BotEngine.zip -> upload to Resources/Server/PhotonBots/BotEngine.zip"
