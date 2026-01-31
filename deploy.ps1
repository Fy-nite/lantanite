# Deploy Lantanite to StarChart VFS

Write-Host "Building Lantanite..." -ForegroundColor Cyan
dotnet build -c Release

if ($LASTEXITCODE -ne 0) {
    Write-Host "Build failed!" -ForegroundColor Red
    exit 1
}

Write-Host "Build successful!" -ForegroundColor Green

# Example: Copy to a local VFS directory
# Adjust this path based on your StarChart VFS structure
# $VFS_PATH = "C:\StarChart\VFS\apps\lantanite"
# New-Item -ItemType Directory -Path $VFS_PATH -Force
# Copy-Item "bin\Release\net10.0\lantanite.dll" -Destination $VFS_PATH

Write-Host @"

Lantanite built successfully!

To deploy to StarChart:
1. Copy bin\Release\net10.0\lantanite.dll to your StarChart VFS
2. Launch from XTerm with: ./lantanite.dll

"@ -ForegroundColor Yellow
