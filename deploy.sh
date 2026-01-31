#!/bin/bash
# Deploy Lantanite to StarChart VFS

echo "Building Lantanite..."
dotnet build -c Release

if [ $? -ne 0 ]; then
    echo "Build failed!"
    exit 1
fi

echo "Copying to StarChart VFS..."
# Adjust this path based on your StarChart VFS structure
VFS_PATH="/apps/lantanite"

# Create directory if it doesn't exist
mkdir -p "$VFS_PATH"

# Copy the DLL
cp bin/Release/net10.0/lantanite.dll "$VFS_PATH/"

echo "Lantanite deployed successfully!"
echo "Launch from XTerm with: ./apps/lantanite/lantanite.dll"
