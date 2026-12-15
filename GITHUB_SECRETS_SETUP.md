# GitHub Secrets Setup - Ready to Add

**Subscription ID**: `66480447-8cad-4f00-a3aa-40b00527fd13`

## Instructions

1. Create GitHub repository at: https://github.com/new
   - Name: `yappy-aca-poc`
   - Visibility: Public or Private

2. Add these 3 secrets to your GitHub repo:
   - Go to: **Settings → Secrets and variables → Actions**
   - Click: **New repository secret**
   - Add each secret below

---

## Secret 1: AZURE_CREDENTIALS

**Name**: `AZURE_CREDENTIALS`

**Value** (entire JSON):
```json
{
  "clientId": "9fcbb40e-1006-4b81-bbe8-805d786c465b",
  "clientSecret": "a8p8Q~gbf4wA4OLYpyExyGcEiWO5~thYqp4TNbDW",
  "subscriptionId": "66480447-8cad-4f00-a3aa-40b00527fd13",
  "tenantId": "07317a16-ab48-4fc6-a7e7-1c17173e8d19",
  "activeDirectoryEndpointUrl": "https://login.microsoftonline.com",
  "resourceManagerEndpointUrl": "https://management.azure.com/",
  "activeDirectoryGraphResourceId": "https://graph.windows.net/",
  "sqlManagementEndpointUrl": "https://management.core.windows.net:8443/",
  "galleryEndpointUrl": "https://gallery.azure.com/",
  "managementEndpointUrl": "https://management.core.windows.net/"
}
```

---

## Secret 2: REGISTRY_USERNAME

**Name**: `REGISTRY_USERNAME`

**Value**:
```
acryappypoc
```

---

## Secret 3: REGISTRY_PASSWORD

**Name**: `REGISTRY_PASSWORD`

**Value**:
```
9qBDdV41cs5m7cjtDvPQdItykbS1qIeIbPgpWZ9YkpZ7grPxs61CJQQJ99CLACYeBjFEqg7NAAACAZCRyTgL
```

---

## Next Steps

1. ✅ You have the Azure credentials (above)
2. ⬜ Create GitHub repository
3. ⬜ Add the 3 secrets to GitHub
4. ⬜ Push code to GitHub
5. ⬜ Watch automatic deployment

---

## Git Commands to Push

```bash
cd D:\ACA
git init
git add .
git commit -m 'Initial commit: Yappy ACA POC'
git remote add origin https://github.com/YOUR_USERNAME/yappy-aca-poc.git
git branch -M main
git push -u origin main
```

---

**Status**: Ready to deploy! All credentials generated and ready to add to GitHub. ✅
