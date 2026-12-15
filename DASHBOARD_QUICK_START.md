# Quick Start: Running the Dashboard Locally

## Overview

The Yappy ACA Dashboard is a Blazor Server application that monitors task processing in real-time. It displays:

- **Statistics**: Total tasks, queued, processing, completed, failed, success rate
- **Task List**: All tasks with status, owner, attempt count, timing, and errors
- **Task Details**: Detailed view with timeline of events for each task
- **Real-time Updates**: Auto-refreshes every 5 seconds

## Prerequisites

✅ .NET SDK 10.0 or later (should already be installed)
✅ SQL Server connection string (optional for demo mode)

## Running Locally

### Option 1: Run with Mock Data (No Database Required)

Perfect for testing the UI without infrastructure:

```bash
cd D:\ACA
dotnet run --project src/Yappy.Dashboard
```

Then open: **http://localhost:5000**

### Option 2: Run with Real Database

If you have SQL Server running:

```bash
# Edit appsettings.json with your connection string
cd D:\ACA\src\Yappy.Dashboard
# Update ConnectionString in appsettings.json

# Run the application
dotnet run --configuration Development
```

## Application Structure

```
src/Yappy.Dashboard/
├── Program.cs                    # Blazor Server setup
├── Components/
│   ├── App.razor                 # Root component
│   ├── Layout/
│   │   └── MainLayout.razor      # Navigation & layout
│   └── Pages/
│       ├── Home.razor            # Welcome page
│       └── Tasks.razor           # Main dashboard
├── Services/
│   ├── TaskDataService.cs        # Data access layer
│   └── ...
├── wwwroot/
│   ├── css/                      # Styling
│   ├── js/                       # JavaScript
│   └── index.html                # Standalone HTML dashboard
└── appsettings.json              # Configuration
```

## Features

### Real-Time Statistics

The dashboard shows 6 key metrics:
- **Total Tasks**: All tasks submitted
- **Queued**: Waiting to be processed
- **Processing**: Currently being handled
- **Completed**: Successfully finished
- **Failed**: Encountered errors
- **Success Rate**: Percentage of completed vs total

### Task List

Sortable table with columns:
- **Status**: Visual badge (Pending, Processing, Completed, Failed)
- **Task ID**: Unique identifier (truncated)
- **Owner**: Application/user that created the task
- **Attempts**: How many times it's been retried
- **Started**: When processing began
- **Completed**: When it finished
- **Duration**: How long it took
- **Error**: Any error message
- **Action**: View details button

### Task Details Modal

Click "Details" on any task to see:
- Full Task ID
- Current status
- Owner and attempt information
- Timestamps (started, completed)
- Error details (if any)
- Event timeline

## Configuration

### appsettings.json

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=.;Database=YappyDB;Trusted_Connection=true;"
  },
  "Logging": {
    "LogLevel": {
      "Default": "Information"
    }
  }
}
```

### appsettings.Development.json

Override for development (local testing):

```json
{
  "DetailedErrors": true,
  "Logging": {
    "LogLevel": {
      "Default": "Debug"
    }
  }
}
```

## Troubleshooting

### "Connection timeout"
- SQL Server may not be running
- Check connection string in appsettings.json
- Run in mock mode instead (no database needed)

### "Port already in use"
- Change port in `Properties/launchSettings.json`
- Or kill the process: `netstat -ano | findstr :5000`

### "Assembly not found"
- Rebuild the solution: `dotnet build --configuration Release`
- Restore packages: `dotnet restore`

## Deployment to Azure Container Apps

Once tested locally, deploy to ACA:

```bash
# 1. Publish the application
dotnet publish src/Yappy.Dashboard -c Release -o ./publish/dashboard

# 2. Build Docker image
docker build -f src/Yappy.Dashboard/Dockerfile `
    -t acryappypoc.azurecr.io/yappy-dashboard:latest .

# 3. Push to container registry
docker push acryappypoc.azurecr.io/yappy-dashboard:latest

# 4. Deploy to ACA
az containerapp create \
    --resource-group rg-yappypoc \
    --name ca-yappy-dashboard \
    --environment cae-yappypoc \
    --image acryappypoc.azurecr.io/yappy-dashboard:latest \
    --ingress external \
    --target-port 8080 \
    --transport http
```

## Monitoring Dashboard Performance

### View Application Logs

```bash
# Real-time logs
dotnet run --project src/Yappy.Dashboard | tail -f

# From ACA
az containerapp logs show -n ca-yappy-dashboard -g rg-yappypoc --tail 50
```

### Check Database Connection

```bash
# Verify SQL Server is accessible
sqlcmd -S <server> -d YappyDB -Q "SELECT TOP 1 * FROM Tasks"
```

### Performance Tips

1. **Increase refresh interval** in Tasks.razor if CPU usage is high:
   ```csharp
   refreshTimer = new System.Timers.Timer(10000); // 10 seconds instead of 5
   ```

2. **Limit table rows** in TaskDataService.GetAllTasksAsync():
   ```csharp
   return await _context.Tasks
       .OrderByDescending(t => t.CreatedUtc)
       .Take(50)  // Show only last 50 tasks
       .ToListAsync();
   ```

3. **Enable response caching**:
   ```csharp
   [ResponseCache(Duration = 2, Location = ResponseCacheLocation.Any)]
   public async Task<ActionResult<IEnumerable<TaskRunDto>>> GetTasks()
   ```

## API Endpoints (Used by Dashboard)

The dashboard calls these API endpoints to fetch data:

```
GET /api/tasks              → List all tasks
GET /api/tasks/{id}         → Get single task details
GET /api/tasks/{id}/events  → Get task event timeline
GET /api/stats              → Get statistics summary
```

## Development Workflow

```bash
# 1. Make changes to Tasks.razor or Services
cd D:\ACA

# 2. Build to check for syntax errors
dotnet build src/Yappy.Dashboard

# 3. Run locally with hot reload
dotnet watch run --project src/Yappy.Dashboard

# 4. Test changes at http://localhost:5000/tasks

# 5. When satisfied, build for deployment
dotnet publish src/Yappy.Dashboard -c Release
```

## Standalone HTML Dashboard

A standalone HTML dashboard is also available at `wwwroot/index.html`:

```bash
# Can be deployed independently of the Blazor app
# Useful for quick monitoring without full Blazor runtime

http://localhost:5000/index.html
```

Features:
- Responsive design
- Bootstrap 5 styling
- Font Awesome icons
- Auto-refreshes every 5 seconds
- Connection status indicator
- Mobile-friendly

## Performance Metrics

Expected performance on Azure Container Apps:

| Metric | Value |
|--------|-------|
| Dashboard Load Time | 500ms - 1s |
| Data Refresh Time | 200ms - 500ms |
| Memory Usage | 100-200MB |
| CPU Usage | <1 vCPU (idle) |
| Concurrent Users | 10-50 |
| Max Tasks Displayed | 100 |

## Support & Documentation

- **Implementation Details**: See `IMPLEMENTATION_SUMMARY.md`
- **Deployment Guide**: See `DEPLOYMENT_GUIDE.md`
- **Quick Reference**: See `QUICKSTART.md`
- **Status Report**: See `DEPLOYMENT_STATUS.md`

## Next Steps

1. ✅ Run dashboard locally: `dotnet run --project src/Yappy.Dashboard`
2. 📊 Send test tasks: `dotnet run --project src/Yappy.Producer -- batch -c 10`
3. 🔍 Monitor dashboard for task updates
4. 🚀 Deploy to Azure when ready

---

**Version**: 1.0.0
**Last Updated**: December 15, 2024
**Status**: Ready for Production
