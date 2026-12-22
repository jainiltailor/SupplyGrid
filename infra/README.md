# SupplyGrid in Azure

Terraform that creates SupplyGrid in Azure, and deletes it again, with one script each. It is designed to cost nothing by using only free allowances. Nothing is created until you run `create.ps1` and type `create`.

## What it creates, and what it costs

Allowances are from Microsoft's documentation for [Container Apps billing](https://learn.microsoft.com/azure/container-apps/billing) and the [SQL Database free offer](https://learn.microsoft.com/azure/azure-sql/database/free-tier). Check them with the [Azure pricing calculator](https://azure.microsoft.com/pricing/calculator/) before creating, because they change.

| Resource | Free allowance each month | How SupplyGrid stays inside it | Expected cost |
|---|---|---|---|
| Container App (API and worker) | 180,000 vCPU seconds, 360,000 GiB seconds, 2 million requests | 0.25 vCPU and 0.5 GiB, and it sleeps when nobody uses it. That is about 200 awake hours free | 0 |
| Azure SQL Database, free offer | 100,000 vCore seconds, 32 GB of data, 32 GB of backups | Pauses after 15 minutes without use, and **pauses instead of charging** when the free amount runs out | 0 |
| Container Apps environment, identity, resource group, budget, Entra app registration | No charge | | 0 |
| Container images | GitHub's container registry is free for public images | Used instead of Azure Container Registry, which costs about £4 a month | 0 |
| Deployment pipeline | GitHub Actions is free for public repositories | Signs in with OpenID Connect, which is also free | 0 |

**Not created, because they can cost money:** Log Analytics (stored logs), Azure Container Registry, dedicated workload profiles, a separate worker that never sleeps, and a remote Terraform state. Live logs work without Log Analytics: `az containerapp logs show --name ca-supplygrid-api --resource-group rg-supplygrid --follow`.

**If the allowances are used up:** the database pauses for the rest of the month. The Container App is the only thing that could charge: about £0.02 for each awake hour over 200 in a month. The budget emails you at half of £5, at £5, and when spending is forecast to pass £5.

## How the cost is checked

- **`terraform test`** checks, without signing in, that the database is on the free offer and pauses instead of billing, that the API sleeps when unused and stays small, and that there is no dedicated workload profile. Changing any of these to a paid setting makes it fail. CI runs it on every pull request, and `create.ps1` runs it before anything else.
- **Before creating,** `create.ps1` stops if a paid Microsoft Defender plan is on in the subscription, because it would charge for the new SQL server.
- **After creating,** it asks Azure whether the database really is on the free offer, and tells you to delete everything if not.
- **Your account:** on an Azure free account that you have not upgraded to pay-as-you-go, Microsoft cannot charge your card at all. Check it under **Cost Management > Subscriptions** in the Azure portal.

**Known limits:** the free database is one per subscription. After a quiet hour, the first request can take about a minute while the database wakes up, and may fail once.

## Security

- **No passwords anywhere.** The API signs in to the database with its managed identity. The database accepts Entra sign-ins only.
- **Login:** an Entra app registration with the same roles as locally: Website, Staff and Manager. You are made a Manager so you can try the live API.
- **The state file** `terraform.tfstate` stays on your computer and is ignored by Git, as are `terraform.tfvars` and saved plans.
- **The database firewall** allows Azure services, because the free Container Apps plan has no fixed address. Every sign-in still needs an Entra identity.

## Create

1. Install the tools: `winget install Hashicorp.Terraform` and `winget install Microsoft.AzureCLI`.
2. Sign in: `az login`.
3. Copy `terraform.tfvars.example` to `terraform.tfvars` and fill in your subscription id and email.
4. Run `.\infra\create.ps1`. Read the plan, then type `create`.

It starts with the latest image the deployment pipeline published. At the end, type `yes` to give the pipeline the Azure ids it needs as repository variables. They are not secrets.

## Deploy

Every merge to main that passes CI runs [deploy.yml](../.github/workflows/deploy.yml):

1. **Publish image:** builds the API image and pushes it to `ghcr.io/jainiltailor/supplygrid-api`, tagged with the commit.
2. **Deploy to Azure:** waits for your approval in the **production** environment, then updates the Container App to that image and checks that `/health` returns 200. It is skipped until Azure exists and the repository variables are set.

**No secrets:** GitHub signs in to Azure with OpenID Connect. Entra trusts only runs of this repository's production environment, and that identity may change the Container App and nothing else.

## Delete

Run `.\infra\destroy.ps1` and type `delete`. It checks afterwards that the resource group is gone.
