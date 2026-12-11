# Day 5 Piece 3: the az commands that create the resource group and the Container Apps environment.
# (infra/deploy.ps1 runs these as steps 1 and 2, then adds the registry, Azure SQL and the app.)

# Sign in and check the subscription
az login
az account show --query "{subscription:name, user:user.name}" -o table

# Container Apps CLI commands (installed as an extension)
az extension add --name containerapp --upgrade

# One-time per subscription: enable the resource providers Container Apps needs
az provider register -n Microsoft.App --wait
az provider register -n Microsoft.OperationalInsights --wait

# 1. Resource group: one container for everything this piece creates
az group create -n thinkschool-rg -l centralindia

# 2. Container Apps environment: the shared boundary (networking, DNS domain, logging).
#    Also creates a Log Analytics workspace that receives every app's console logs.
az containerapp env create -n thinkschool-env -g thinkschool-rg -l centralindia

# 3. Show it (output saved in env-show.json)
az containerapp env show -n thinkschool-env -g thinkschool-rg -o json
