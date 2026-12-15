# Yappy Dashboard - Task Status Monitor

A real-time Blazor Server web application for monitoring and visualizing the status of long-running Service Bus tasks processed by the Yappy ACA POC.

## Features

### 📊 Dashboard Overview
- **Real-time Task Statistics**
  - Total tasks
  - ⏳ Queued (Pending)
  - ⚙️ Processing
  - ✅ Completed
  - ❌ Failed

- **Auto-Refresh**: Updates every 5 seconds automatically
- **Task List Table**: Shows all tasks with:
  - Task ID (truncated)
  - Status with visual indicators
  - Owner ID (Replica ID or Execution ID)
  - Attempt count
  - Started time
  - Completed time
  - Duration in seconds
  - Error messages (with tooltip on hover)
  - Details button

### 🔍 Task Details Modal
Click "📋 Details" on any task to view:
- Full task ID
- Current status
- Ownership information
- Attempt count
- Timestamps (started, completed)
- Execution duration
- Error message (if any)
- **Task Events Timeline**:
  - Event type with icon
  - Timestamp
  - Associated replica/execution ID
  - Delivery count
  - Additional details

### 🎨 UI Components
- Bootstrap 5 styling
- Responsive cards for statistics
- Color-coded status indicators
  - 🟡 Yellow: Pending/Queued
  - 🔵 Blue: Processing
  - 🟢 Green: Completed
  - 🔴 Red: Failed
- Modal dialog for detailed task view
- Timeline visualization for events

## Architecture

```
Components/
├── Pages/
│   ├── Tasks.razor          ← Main dashboard page
│   └── Home.razor           ← Landing page
├── App.razor                ← Root component
└── Layout/
    └── NavMenu.razor        ← Navigation

Services/
├── TaskDataService.cs       ← Data fetching service
├── Dtos/
│   ├── TaskRunDto.cs
│   ├── DashboardStatsDto.cs
│   ├── TaskEventDto.cs
│   └── TaskEventTypeEnum.cs

wwwroot/
├── css/
│   └── app.css              ← Custom styles
├── js/
│   └── app.js               ← Client-side logic
└── lib/
    └── bootstrap/           ← Bootstrap CSS/JS
```

## Running Locally

### Prerequisites
- .NET 10.0 SDK or later
- Blazor Server support
- SQL Server connection
- Azure Service Bus access

### Setup

1. **Configure Connection Strings**
   
   Edit `appsettings.json`:
   ```json
   {
     "Logging": {
       "LogLevel": {
         "Default": "Information"
       }
     },
     "AllowedHosts": "*",
     "ConnectionStrings": {
       "SqlConnection": "Server=localhost;Database=yappy;User Id=sa;Password=YourPassword123!;TrustServerCertificate=true;",
       "ServiceBusConnection": "Endpoint=sb://your-namespace.servicebus.windows.net/;SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=..."
     }
   }
   ```

2. **Initialize Database** (if not done)
   ```bash
   cd src/Yappy.Dashboard
   dotnet ef database update
   ```

3. **Run the Application**
   ```bash
   cd src/Yappy.Dashboard
   dotnet run
   ```

4. **Access the Dashboard**
   ```
   https://localhost:5001/tasks
   ```

## Development

### Project Structure
```
Yappy.Dashboard.csproj
├── Components/
│   ├── Pages/Tasks.razor
│   ├── App.razor
│   └── Layout/
├── Services/
│   └── TaskDataService.cs
├── Dtos/
│   ├── TaskRunDto.cs
│   ├── DashboardStatsDto.cs
│   └── TaskEventDto.cs
├── Program.cs
├── appsettings.json
└── wwwroot/
```

### Key Services

#### TaskDataService
Provides data access methods:
- `GetAllTasksAsync()` - Fetch all tasks
- `GetStatsAsync()` - Fetch dashboard statistics
- `GetTaskByIdAsync(taskId)` - Get specific task details
- `GetTaskEventsAsync(taskId)` - Get task event history

**Location**: `Services/TaskDataService.cs`

### Razor Components

#### Tasks.razor (Main Dashboard)
- **Path**: `Components/Pages/Tasks.razor`
- **Features**:
  - Statistics cards
  - Task list table with pagination
  - Task details modal
  - Event timeline
  - Auto-refresh timer
- **Methods**:
  - `OnInitializedAsync()` - Initialize and start auto-refresh
  - `RefreshData()` - Fetch latest data
  - `ViewDetails(taskId)` - Load task details
  - `CloseDetails()` - Close modal
- **Lifecycle**:
  - Implements `IAsyncDisposable` for cleanup
  - Timer cleanup on disposal

## Deployment

### Docker Deployment

1. **Build Docker Image**
   ```bash
   docker build --platform linux/amd64 \
       -f src/Yappy.Dashboard/Dockerfile \
       -t your-registry.azurecr.io/yappy-dashboard:latest .
   ```

2. **Push to Registry**
   ```bash
   docker push your-registry.azurecr.io/yappy-dashboard:latest
   ```

3. **Deploy to ACA**
   ```bash
   az containerapp create \
       --resource-group rg-yappypoc \
       --name ca-yappy-dashboard \
       --environment cae-yappypoc \
       --image your-registry.azurecr.io/yappy-dashboard:latest \
       --ingress external \
       --target-port 8080 \
       --env-vars \
           SqlConnection="..." \
           ServiceBusConnection="..."
   ```

### Environment Variables for Deployment

Required for Azure deployment:
- `SqlConnection` - SQL Database connection string
- `ServiceBusConnection` - Service Bus connection string
- `ApplicationInsights__InstrumentationKey` - App Insights key (optional)

## Data Models

### TaskRunDto
```csharp
public class TaskRunDto
{
    public Guid TaskId { get; set; }
    public string Status { get; set; }
    public int Attempt { get; set; }
    public string OwnerId { get; set; }
    public DateTime? StartedUtc { get; set; }
    public DateTime? CompletedUtc { get; set; }
    public TimeSpan? Duration { get; set; }
    public string Error { get; set; }
}
```

### DashboardStatsDto
```csharp
public class DashboardStatsDto
{
    public int Total { get; set; }
    public int Pending { get; set; }
    public int Processing { get; set; }
    public int Completed { get; set; }
    public int Failed { get; set; }
}
```

### TaskEventDto
```csharp
public class TaskEventDto
{
    public Guid TaskId { get; set; }
    public string EventType { get; set; }
    public string EventIcon { get; set; }
    public string ReplicaId { get; set; }
    public int? DeliveryCount { get; set; }
    public string Detail { get; set; }
    public DateTime TimestampUtc { get; set; }
}
```

## Monitoring

### Application Insights Integration
When deployed to Azure, the dashboard integrates with Application Insights for:
- Request tracing
- Performance monitoring
- Dependency tracking
- Custom metrics

### Logs
Check container logs:
```bash
az containerapp logs show -n ca-yappy-dashboard -g rg-yappypoc --tail 50
```

## Troubleshooting

### Dashboard Not Loading Tasks
1. Verify SQL Server connection string in `appsettings.json`
2. Check if database tables exist
3. Run migrations: `dotnet ef database update`
4. Check application logs for errors

### Auto-Refresh Not Working
1. Check browser console for JavaScript errors
2. Verify Service Bus connection
3. Ensure `RefreshData()` method completes without errors

### Styling Issues
1. Clear browser cache
2. Verify Bootstrap CSS is loaded
3. Check `wwwroot/css/app.css` for custom styles

### Connection Timeout
1. Verify firewall rules allow access to SQL Server
2. Check Service Bus connection string
3. Ensure managed identity has correct permissions (if using Azure)

## Performance Considerations

- **Refresh Rate**: 5 seconds (adjustable in `Tasks.razor`)
- **Task List**: Shows first 100 tasks (configure pagination as needed)
- **Data Cache**: No caching implemented; real-time queries each refresh
- **Connections**: Auto-disposal of resources; no connection leaks

For large datasets (1000+ tasks):
1. Add pagination to task list
2. Implement data caching with TTL
3. Use Azure SQL read replicas
4. Consider virtual scrolling for performance

## Security Considerations

1. **Authentication**: Implement ASP.NET Core authentication if needed
2. **Authorization**: Add role-based access control
3. **Secrets**: Use Azure Key Vault for connection strings
4. **HTTPS**: Enable in production
5. **Network**: Deploy behind WAF/Application Gateway
6. **CORS**: Configure appropriately for API calls

## Future Enhancements

- [ ] Task filtering and sorting
- [ ] Advanced search capabilities
- [ ] Real-time SignalR updates instead of polling
- [ ] Task restart/retry functionality
- [ ] Export task data (CSV, JSON)
- [ ] Performance analytics and charts
- [ ] Email notifications on failures
- [ ] Task rate limiting visualization
- [ ] Dark mode support
- [ ] Mobile-responsive improvements

## References

- [Blazor Server Documentation](https://learn.microsoft.com/aspnet/core/blazor/)
- [Bootstrap 5 Documentation](https://getbootstrap.com/docs/5.0/)
- [Azure Container Apps](https://learn.microsoft.com/azure/container-apps/)
- [Application Insights](https://learn.microsoft.com/azure/azure-monitor/app/app-insights-overview)
