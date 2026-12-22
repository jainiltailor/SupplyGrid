# Deletes everything create.ps1 made: the resource group, the budget and the Entra app registration.
# Run from the repository folder: .\infra\destroy.ps1
& {
  Set-Location $PSScriptRoot
  if (-not (Test-Path terraform.tfstate)) { Write-Host 'No terraform.tfstate here, so there is nothing this computer created.'; return }
  terraform init -input=false;                        if ($LASTEXITCODE -ne 0) { return }
  terraform plan -destroy -input=false -out destroy.tfplan; if ($LASTEXITCODE -ne 0) { return }

  Write-Host ''
  Write-Host 'Everything listed above will be deleted, including the database and its data.' -ForegroundColor Yellow
  $answer = Read-Host 'Type delete to delete it'
  if ($answer -ne 'delete') { Write-Host 'Nothing was deleted.'; Remove-Item destroy.tfplan; return }

  terraform apply -input=false destroy.tfplan
  $applied = $LASTEXITCODE
  Remove-Item destroy.tfplan
  if ($applied -ne 0) { Write-Host 'Deletion stopped part-way. Run this again.'; return }

  # Checks Azure itself, not only Terraform's record.
  $left = az group exists --name rg-supplygrid
  if ($left -eq 'true') { Write-Host 'The resource group rg-supplygrid still exists. Check it in the Azure portal.' -ForegroundColor Red }
  else { Write-Host 'Everything is deleted. Nothing is left to charge for.' -ForegroundColor Green }
}
