$subjects = @{
      dev  = 'repo:Cheranga/coding-delights:environment:dev'
      qa   = 'repo:Cheranga/coding-delights:environment:qa'
      prod = 'repo:Cheranga/coding-delights:environment:prod'
  }
  $credentialFile = Join-Path ([System.IO.Path]::GetTempPath()) 'coding-delights-federated-credential.json'
  if (Test-Path -LiteralPath $credentialFile) { throw "File already exists: $credentialFile" }
  try {
      foreach ($envName in @('dev', 'qa', 'prod')) {
          $credential = @{
              name = "github-$envName"
              issuer = 'https://token.actions.githubusercontent.com'
              subject = $subjects[$envName]
              audiences = @('api://AzureADTokenExchange')
          } | ConvertTo-Json
          [System.IO.File]::WriteAllText($credentialFile, $credential, [System.Text.UTF8Encoding]::new($false))
          az ad app federated-credential create --id $clientId --parameters $credentialFile --output none
          if ($LASTEXITCODE -ne 0) { throw "Could not create credential for $envName." }
      }
  }
  finally {
      if (Test-Path -LiteralPath $credentialFile) { Remove-Item -LiteralPath $credentialFile }
  }
  az ad app federated-credential list --id $clientId --output table