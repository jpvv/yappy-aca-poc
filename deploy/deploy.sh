#!/bin/bash
# Yappy ACA POC Deployment Script

set -e

# Configuration
SUBSCRIPTION_ID="${SUBSCRIPTION_ID:-}"
RESOURCE_GROUP="${RESOURCE_GROUP:-rg-yappypoc}"
LOCATION="${LOCATION:-eastus}"
PREFIX="${PREFIX:-yappypoc}"
ENVIRONMENT="${ENVIRONMENT:-poc}"
IMAGE_TAG="${IMAGE_TAG:-latest}"

# Colors for output
RED='\033[0;31m'
GREEN='\033[0;32m'
YELLOW='\033[1;33m'
NC='\033[0m' # No Color

echo -e "${GREEN}=== Yappy ACA POC Deployment ===${NC}"

# Check prerequisites
echo -e "${YELLOW}Checking prerequisites...${NC}"
command -v az >/dev/null 2>&1 || { echo -e "${RED}Azure CLI not found${NC}"; exit 1; }
command -v dotnet >/dev/null 2>&1 || { echo -e "${RED}.NET SDK not found${NC}"; exit 1; }
command -v docker >/dev/null 2>&1 || { echo -e "${RED}Docker not found${NC}"; exit 1; }

# Set subscription
if [ -n "$SUBSCRIPTION_ID" ]; then
    echo -e "${YELLOW}Setting subscription to $SUBSCRIPTION_ID...${NC}"
    az account set --subscription "$SUBSCRIPTION_ID"
fi

# Register providers
echo -e "${YELLOW}Registering resource providers...${NC}"
for ns in Microsoft.App Microsoft.OperationalInsights Microsoft.ServiceBus \
          Microsoft.ContainerRegistry Microsoft.Sql Microsoft.Storage \
          Microsoft.KeyVault Microsoft.AppConfiguration; do
    az provider register --namespace $ns --no-wait
done

# Create resource group
echo -e "${YELLOW}Creating resource group $RESOURCE_GROUP...${NC}"
az group create -n "$RESOURCE_GROUP" -l "$LOCATION" || true

# Deploy infrastructure
echo -e "${YELLOW}Deploying infrastructure with Bicep...${NC}"
DEPLOY_OUTPUT=$(az deployment group create \
    -g "$RESOURCE_GROUP" \
    -f infra/main.bicep \
    --parameters prefix="$PREFIX" location="$LOCATION" environment="$ENVIRONMENT" \
    --query 'properties.outputs' \
    -o json)

# Extract outputs
ACR_URL=$(echo "$DEPLOY_OUTPUT" | jq -r '.containerRegistryUrl.value')
SB_NAMESPACE=$(echo "$DEPLOY_OUTPUT" | jq -r '.serviceBusNamespace.value')
SQL_SERVER=$(echo "$DEPLOY_OUTPUT" | jq -r '.sqlServerName.value')
SQL_DB=$(echo "$DEPLOY_OUTPUT" | jq -r '.sqlDatabaseName.value')
STORAGE_ACCOUNT=$(echo "$DEPLOY_OUTPUT" | jq -r '.storageAccountName.value')
IDENTITY_ID=$(echo "$DEPLOY_OUTPUT" | jq -r '.managedIdentityId.value')

echo -e "${GREEN}Infrastructure deployed successfully${NC}"
echo "ACR URL: $ACR_URL"
echo "Service Bus: $SB_NAMESPACE"
echo "SQL Server: $SQL_SERVER"

# Initialize SQL Database
echo -e "${YELLOW}Initializing SQL database...${NC}"
./deploy/scripts/init-sql.sh "$RESOURCE_GROUP" "$SQL_SERVER" "$SQL_DB" || true

# Build and push Docker images
echo -e "${YELLOW}Building Docker images...${NC}"
az acr login -n "${ACR_URL%%.*}"

docker build --platform linux/amd64 \
    -f src/Yappy.Worker.App/Dockerfile \
    -t "$ACR_URL/yappy-worker-app:$IMAGE_TAG" .

echo -e "${YELLOW}Pushing images to ACR...${NC}"
docker push "$ACR_URL/yappy-worker-app:$IMAGE_TAG"

echo -e "${GREEN}Deployment completed successfully!${NC}"
echo "Next steps:"
echo "1. Configure ACA App and Job with the pushed images"
echo "2. Run tests with: ./deploy/scripts/run-tests.sh"
echo "3. Collect evidence with: ./deploy/scripts/collect-evidence.sh"
echo "4. Cleanup with: az group delete -n $RESOURCE_GROUP --yes --no-wait"
