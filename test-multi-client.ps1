#!/usr/bin/env pwsh
# Multi-Client Test Script for FlightBridge
# Tests broadcast functionality with multiple simultaneous clients

Write-Host "═══════════════════════════════════════════════════" -ForegroundColor Cyan
Write-Host "    FlightBridge Multi-Client Broadcast Test" -ForegroundColor Cyan
Write-Host "═══════════════════════════════════════════════════`n" -ForegroundColor Cyan

# Number of clients to launch
$clientCount = 3

Write-Host "📋 Test Configuration:" -ForegroundColor Yellow
Write-Host "   Clients: $clientCount"
Write-Host "   Server: ws://localhost:9000/flightbridge`n"

# Check if server is running
Write-Host "🔍 Checking if server is running..." -ForegroundColor Yellow
try {
	$response = Invoke-WebRequest -Uri "http://localhost:9000" -Method HEAD -TimeoutSec 2 -ErrorAction Stop
	Write-Host "   ✓ Server appears to be running`n" -ForegroundColor Green
}
catch {
	Write-Host "   ❌ Server is not running!" -ForegroundColor Red
	Write-Host "   Please start the server first:" -ForegroundColor Red
	Write-Host "   dotnet run --project FlightBridge.ServerHost`n" -ForegroundColor Red
	exit 1
}

# Build the client project first
Write-Host "🔨 Building client project..." -ForegroundColor Yellow
$buildResult = dotnet build FlightBridge.Examples/FlightBridge.Examples.csproj -v quiet
if ($LASTEXITCODE -ne 0) {
	Write-Host "   ❌ Build failed!`n" -ForegroundColor Red
	exit 1
}
Write-Host "   ✓ Build successful`n" -ForegroundColor Green

# Launch clients
Write-Host "🚀 Launching $clientCount clients..." -ForegroundColor Yellow
$jobs = @()

for ($i = 1; $i -le $clientCount; $i++) {
	Write-Host "   Starting Client #$i..." -ForegroundColor Cyan

	$job = Start-Job -ScriptBlock {
		param($clientNum)

		# Run the client
		$process = Start-Process -FilePath "dotnet" `
			-ArgumentList "run", "--project", "FlightBridge.Examples/FlightBridge.Examples.csproj", "--no-build" `
			-NoNewWindow `
			-PassThru `
			-RedirectStandardOutput "client$clientNum-output.log" `
			-RedirectStandardError "client$clientNum-error.log"

		return $process.Id
	} -ArgumentList $i

	$jobs += $job
	Start-Sleep -Milliseconds 500  # Stagger client launches
}

Write-Host "`n   ✓ All $clientCount clients launched`n" -ForegroundColor Green

# Wait for clients to connect
Write-Host "⏳ Waiting for clients to connect (5 seconds)..." -ForegroundColor Yellow
Start-Sleep -Seconds 5

# Display instructions
Write-Host "`n═══════════════════════════════════════════════════" -ForegroundColor Cyan
Write-Host "    Clients are running in background" -ForegroundColor Cyan
Write-Host "═══════════════════════════════════════════════════`n" -ForegroundColor Cyan

Write-Host "📊 Check the server output to verify:" -ForegroundColor Yellow
Write-Host "   - $clientCount clients connected"
Write-Host "   - Heartbeats being sent"
Write-Host "   - Status updates showing multiple connections`n"

Write-Host "📝 Client output logs:" -ForegroundColor Yellow
for ($i = 1; $i -le $clientCount; $i++) {
	Write-Host "   Client #$i: client$i-output.log" -ForegroundColor Cyan
}

Write-Host "`n💡 To stop all clients:" -ForegroundColor Yellow
Write-Host "   Get-Process | Where-Object {`$_.ProcessName -like 'FlightBridge.Examples'} | Stop-Process`n"

Write-Host "⌨  Press Enter to stop all test clients..." -ForegroundColor Green
Read-Host

# Stop all clients
Write-Host "`n🛑 Stopping all clients..." -ForegroundColor Yellow
Get-Process | Where-Object {$_.ProcessName -like 'FlightBridge.Examples'} | Stop-Process -Force
Write-Host "   ✓ All clients stopped`n" -ForegroundColor Green

# Clean up logs
Write-Host "🧹 Cleaning up log files..." -ForegroundColor Yellow
Remove-Item "client*-output.log" -ErrorAction SilentlyContinue
Remove-Item "client*-error.log" -ErrorAction SilentlyContinue
Write-Host "   ✓ Cleanup complete`n" -ForegroundColor Green

Write-Host "═══════════════════════════════════════════════════" -ForegroundColor Cyan
Write-Host "    Test Complete" -ForegroundColor Cyan
Write-Host "═══════════════════════════════════════════════════`n" -ForegroundColor Cyan
