#!/usr/bin/env bash
# Creates a free Windows web app on Azure and lets GitHub deploy to it without a stored password.
# Run it in Azure Cloud Shell. It is safe to run again: an existing app is kept.
# Usage: bash connect-azure.sh <owner/repository> [name] [region]
set -euo pipefail

repository=${1:?Give the repository, for example: owner/expense-tracker}
group=${2:-expense-tracker}
region=${3:-italynorth}

stop() { echo "STOPPED: $1" >&2; exit 1; }

az group create --name "$group" --location "$region" --output none
app=$(az webapp list --resource-group "$group" --query "[].name" --output tsv)
if [ -z "$app" ]; then
    echo "Creating the web app..."
    app=$group
    plan=$(az appservice plan list --resource-group "$group" --query "[0].name" --output tsv)
    # Keep an existing plan, because Azure limits how often plans can be created.
    if [ -z "$plan" ]; then
        plan=$app-plan
        # Azure creates a Linux plan unless told otherwise.
        az appservice plan create --resource-group "$group" --name "$plan" --location "$region" --sku F1 \
            --is-linux false --output none
    fi
    # Without a runtime, this fails on a Linux plan, so a Linux app is never created.
    az webapp create --resource-group "$group" --name "$app" --plan "$plan" --domain-name-scope TenantReuse --output none
fi
[ "$(wc -l <<< "$app")" -eq 1 ] || stop "There is more than one web app in '$group'."

# Check the price first, so nothing is set up on a paid plan by mistake.
plans=$(az appservice plan list --resource-group "$group" --query "[].sku.name" --output tsv)
[ "$plans" = "F1" ] || stop "The plan is '${plans:-not found}', not the free F1 plan."
# Azure cannot change this later. The package is for Windows, and SQLite can lock up on Azure's Linux storage.
kind=$(az webapp show --resource-group "$group" --name "$app" --query kind --output tsv)
case $kind in *linux*) stop "The web app '$app' runs on Linux. It must run on Windows." ;; esac
echo "The plan is F1 (free) and runs on Windows."

echo "Setting up the app..."
az webapp update --resource-group "$group" --name "$app" --https-only true --output none
az webapp config set --resource-group "$group" --name "$app" --min-tls-version 1.2 --ftps-state Disabled --output none

settings=(WEBSITE_RUN_FROM_PACKAGE=1)
saved=$(az webapp config appsettings list --resource-group "$group" --name "$app" --query "[?name=='Setup__Code'].name" --output tsv)
# Keep an existing setup code. It is not shown here, so it cannot be copied by accident.
[ -n "$saved" ] || settings+=("Setup__Code=$(openssl rand -hex 24)")
az webapp config appsettings set --resource-group "$group" --name "$app" --settings "${settings[@]}" --output none

echo "Connecting GitHub..."
# GitHub names new repositories with their ID numbers, so nobody can reuse the name later.
subject=$(curl -fsS "https://api.github.com/repos/$repository" \
    | jq -er '"repo:\(.owner.login)@\(.owner.id)/\(.name)@\(.id):ref:refs/heads/main"')
location=$(az webapp show --resource-group "$group" --name "$app" --query location --output tsv)
az provider register --namespace Microsoft.ManagedIdentity --wait
az identity create --resource-group "$group" --name "$app-github" --location "$location" --output none
az identity federated-credential create --resource-group "$group" --identity-name "$app-github" --name github-main \
    --issuer https://token.actions.githubusercontent.com --subject "$subject" \
    --audiences api://AzureADTokenExchange --output none

# This identity can manage this one app and nothing else.
az role assignment create --role "Website Contributor" --assignee-principal-type ServicePrincipal \
    --assignee-object-id "$(az identity show --resource-group "$group" --name "$app-github" --query principalId --output tsv)" \
    --scope "$(az webapp show --resource-group "$group" --name "$app" --query id --output tsv)" --output none

echo
echo "DONE. These five lines are not passwords:"
echo "AZURE_CLIENT_ID=$(az identity show --resource-group "$group" --name "$app-github" --query clientId --output tsv)"
echo "AZURE_TENANT_ID=$(az account show --query tenantId --output tsv)"
echo "AZURE_SUBSCRIPTION_ID=$(az account show --query id --output tsv)"
echo "AZURE_APP_NAME=$app"
echo "ADDRESS=https://$(az webapp show --resource-group "$group" --name "$app" --query defaultHostName --output tsv)"
