#!/bin/bash
# Initialize SQL Database with schema

RESOURCE_GROUP=$1
SQL_SERVER=$2
SQL_DB=$3

if [ -z "$RESOURCE_GROUP" ] || [ -z "$SQL_SERVER" ] || [ -z "$SQL_DB" ]; then
    echo "Usage: $0 <resource_group> <sql_server> <sql_db>"
    exit 1
fi

echo "Initializing SQL database..."

# Create SQL scripts
SQL_SCRIPT=$(cat <<'EOF'
CREATE TABLE dbo.TaskRun (
    TaskId            UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
    Status            VARCHAR(20)      NOT NULL,
    Attempt           INT              NOT NULL DEFAULT 0,
    OwnerId           NVARCHAR(200)    NULL,
    LeaseUntilUtc     DATETIME2        NULL,
    StartedUtc        DATETIME2        NULL,
    CompletedUtc      DATETIME2        NULL,
    LastCheckpointUtc DATETIME2        NULL,
    Error             NVARCHAR(MAX)    NULL
);

CREATE TABLE dbo.TaskCheckpoint (
    TaskId         UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
    Step           INT              NOT NULL,
    CheckpointData NVARCHAR(MAX)    NULL,
    UpdatedUtc     DATETIME2        NOT NULL
);

CREATE TABLE dbo.TaskEvent (
    Id           BIGINT IDENTITY PRIMARY KEY,
    TaskId       UNIQUEIDENTIFIER NOT NULL,
    EventType    VARCHAR(50)      NOT NULL,
    ReplicaId    NVARCHAR(200)    NULL,
    ExecutionId  NVARCHAR(200)    NULL,
    DeliveryCount INT             NULL,
    Detail       NVARCHAR(MAX)    NULL,
    TimestampUtc DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME()
);

CREATE INDEX idx_TaskRun_Status ON dbo.TaskRun(Status);
CREATE INDEX idx_TaskEvent_TaskId ON dbo.TaskEvent(TaskId);
CREATE INDEX idx_TaskEvent_TimestampUtc ON dbo.TaskEvent(TimestampUtc);

PRINT 'Database schema initialized successfully'
EOF
)

# Save to file
echo "$SQL_SCRIPT" > /tmp/init.sql

# Execute using sqlcmd (requires mssql-tools)
sqlcmd -S "$SQL_SERVER.database.windows.net" -d "$SQL_DB" \
    -U sqladmin -P "$(az keyvault secret show --vault-name kv-yappypoc --name sql-password --query value -o tsv)" \
    -i /tmp/init.sql

echo "Database initialization completed"
