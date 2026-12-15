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

**Value**: The JSON output from the following command:
```bash
az ad sp create-for-rbac --name 'yappy-github' --role contributor \
  --scopes /subscriptions/66480447-8cad-4f00-a3aa-40b00527fd13/resourceGroups/rg-yappypoc \
  --sdk-auth
```

(See separate secure message for actual credentials)

---

## Secret 2: REGISTRY_USERNAME

**Name**: `REGISTRY_USERNAME`

**Value**: The output from:
```bash
az acr show -n acryappypoc --query name -o tsv
```

Should be: `acryappypoc`

---

## Secret 3: REGISTRY_PASSWORD

**Name**: `REGISTRY_PASSWORD`

**Value**: The output from:
```bash
az acr credential show -n acryappypoc --query "passwords[0].value" -o tsv
```

(See separate secure message for actual credentials)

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
