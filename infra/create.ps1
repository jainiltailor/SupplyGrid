# Creates SupplyGrid in Azure. Shows the plan first and creates nothing until you type create.
# Run from the repository folder: .\infra\create.ps1
& {
  Set-Location $PSScriptRoot
  if (-not (Get-Command terraform -ErrorAction SilentlyContinue)) { Write-Host 'Terraform is not installed. Run: winget install Hashicorp.Terraform'; return }
  if (-not (Get-Command az -ErrorAction SilentlyContinue)) { Write-Host 'The Azure CLI is not installed. Run: winget install Microsoft.AzureCLI'; return }
  if (-not (Test-Path terraform.tfvars)) { Write-Host 'Copy terraform.tfvars.example to terraform.tfvars and fill in your subscription id and email first.'; return }

  $account = az account show --query "{name:name, id:id}" -o json 2>$null | ConvertFrom-Json
  if ($null -eq $account) { Write-Host 'Not signed in to Azure. Run: az login'; return }
  Write-Host "Azure subscription: $($account.name) ($($account.id))"

  # Microsoft Defender plans are billed per server. They are off unless someone turned them on, but if
  # one is on for this subscription, the new SQL server would be charged.
  $paidDefender = @(az security pricing list --query "value[?pricingTier=='Standard'].name" -o tsv 2>$null)
  if ($paidDefender.Count -gt 0) {
    Write-Host "Paid Microsoft Defender plans are on in this subscription: $($paidDefender -join ', '). They would charge for the new resources. Nothing was created." -ForegroundColor Red
    return
  }

  terraform init -input=false;                        if ($LASTEXITCODE -ne 0) { return }
  terraform validate;                                 if ($LASTEXITCODE -ne 0) { return }
  # Fails if any setting that decides the cost is not the free one.
  terraform test;                                     if ($LASTEXITCODE -ne 0) { Write-Host 'The cost check failed. Nothing was created.' -ForegroundColor Red; return }
  terraform plan -input=false -out supplygrid.tfplan; if ($LASTEXITCODE -ne 0) { return }

  Write-Host ''
  Write-Host 'Read the plan above. The expected cost is 0: every resource uses a free allowance (see infra/README.md).' -ForegroundColor Yellow
  $answer = Read-Host 'Type create to create these resources in Azure'
  if ($answer -ne 'create') { Write-Host 'Nothing was created.'; Remove-Item supplygrid.tfplan; return }

  terraform apply -input=false supplygrid.tfplan
  $applied = $LASTEXITCODE
  Remove-Item supplygrid.tfplan
  if ($applied -ne 0) { Write-Host 'Creation stopped part-way. Run .\infra\destroy.ps1 to remove what was created.'; return }
  # Asks Azure itself whether the database really is on the free offer.
  $server = terraform output -raw sql_server
  $db = az sql db show --resource-group rg-supplygrid --server $server --name supplygrid --query "{free:useFreeLimit, whenUsedUp:freeLimitExhaustionBehavior}" -o json | ConvertFrom-Json
  if ($db.free -ne $true -or $db.whenUsedUp -ne 'AutoPause') {
    Write-Host "The database is NOT on the free offer (free: $($db.free), when used up: $($db.whenUsedUp)). Run .\infra\destroy.ps1 now." -ForegroundColor Red
    return
  }
  Write-Host 'Checked in Azure: the database is on the free offer and pauses when the free amount is used up.'
  Write-Host ''
  terraform output

  # The deployment pipeline reads these repository variables. They are not secrets.
  Write-Host ''
  $answer = Read-Host 'Type yes to give the GitHub deployment pipeline these Azure ids as repository variables'
  if ($answer -eq 'yes') {
    $vars = terraform output -json github_variables | ConvertFrom-Json
    foreach ($name in 'AZURE_CLIENT_ID', 'AZURE_TENANT_ID', 'AZURE_SUBSCRIPTION_ID') {
      gh variable set $name --body $vars.$name
      if ($LASTEXITCODE -ne 0) { Write-Host "Could not set $name. Set it under Settings > Secrets and variables > Actions > Variables."; break }
    }
  }
  Write-Host ''
  Write-Host 'SupplyGrid is in Azure. Remove everything with .\infra\destroy.ps1' -ForegroundColor Green
}
