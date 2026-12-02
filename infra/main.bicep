// 空室状態監視システムの Azure インフラ定義。
// 詳細設計書 §11 の構成（Functions / Cosmos DB サーバーレス / Static Web Apps）に対応する。
//
// デプロイはリソースグループスコープで行う。
//   az deployment group create --resource-group <rg> --template-file main.bicep \
//     --parameters main.parameters.json

@description('デプロイ先リージョン（サブスクリプションの許可リージョンに合わせる）')
param location string = 'eastasia'

@description('Cosmos DB のリージョン（リージョン容量・アクセス制限がある場合は個別に指定する）')
param cosmosLocation string = location

@description('Static Web Apps のリージョン（Free プランは利用可能リージョンが限定される）')
param staticWebAppLocation string = 'eastasia'

@description('リソース名のプレフィックス')
param namePrefix string = 'vacancy'

@secure()
@description('ゲートウェイが ingest を呼ぶ際の API キー')
param gatewayApiKey string

@description('Cosmos DB データベース名')
param databaseName string = 'vacancy-db'

var uniqueSuffix = uniqueString(resourceGroup().id, namePrefix)

var storageName = toLower('st${namePrefix}${uniqueSuffix}')
var functionsName = '${namePrefix}-fn-${uniqueSuffix}'
var staticWebAppName = '${namePrefix}-swa-${uniqueSuffix}'
var cosmosAccountName = toLower('${namePrefix}-cosmos-${uniqueSuffix}')
var appServicePlanName = '${namePrefix}-asp-${uniqueSuffix}'

// --- Functions 用ストレージアカウント ---------------------------------
resource storage 'Microsoft.Storage/storageAccounts@2023-05-01' = {
  name: storageName
  location: location
  sku: {
    name: 'Standard_LRS'
  }
  kind: 'StorageV2'
  properties: {
    supportsHttpsTrafficOnly: true
    minimumTlsVersion: 'TLS1_2'
  }
}

// --- Cosmos DB（サーバーレス） ----------------------------------------
resource cosmos 'Microsoft.DocumentDB/databaseAccounts@2024-08-15' = {
  name: cosmosAccountName
  location: cosmosLocation
  kind: 'GlobalDocumentDB'
  properties: {
    databaseAccountOfferType: 'Standard'
    capabilities: [
      {
        name: 'EnableServerless'
      }
    ]
    locations: [
      {
        locationName: cosmosLocation
        failoverPriority: 0
        isZoneRedundant: false
      }
    ]
    consistencyPolicy: {
      defaultConsistencyLevel: 'Session'
    }
  }
}

resource sqlDatabase 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases@2024-08-15' = {
  parent: cosmos
  name: databaseName
  properties: {
    resource: {
      id: databaseName
    }
  }
}

// 最新状態（1 件/部屋、TTL なし）
resource currentState 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases/containers@2024-08-15' = {
  parent: sqlDatabase
  name: 'current_state'
  properties: {
    resource: {
      id: 'current_state'
      partitionKey: {
        paths: [
          '/room_id'
        ]
        kind: 'Hash'
      }
    }
  }
}

// 状態変化履歴（30 日 TTL）
resource stateHistory 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases/containers@2024-08-15' = {
  parent: sqlDatabase
  name: 'state_history'
  properties: {
    resource: {
      id: 'state_history'
      partitionKey: {
        paths: [
          '/room_id'
        ]
        kind: 'Hash'
      }
      defaultTtl: 2592000
    }
  }
}

// テレメトリ（30 日 TTL）
resource telemetry 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases/containers@2024-08-15' = {
  parent: sqlDatabase
  name: 'telemetry'
  properties: {
    resource: {
      id: 'telemetry'
      partitionKey: {
        paths: [
          '/room_id'
        ]
        kind: 'Hash'
      }
      defaultTtl: 2592000
    }
  }
}

// --- Azure Functions（消費プラン / Linux / Python） -------------------
resource appServicePlan 'Microsoft.Web/serverfarms@2023-12-01' = {
  name: appServicePlanName
  location: location
  kind: 'functionapp'
  sku: {
    name: 'Y1'
    tier: 'Dynamic'
  }
  properties: {
    reserved: true // Linux
  }
}

resource functionApp 'Microsoft.Web/sites@2023-12-01' = {
  name: functionsName
  location: location
  kind: 'functionapp,linux'
  properties: {
    serverFarmId: appServicePlan.id
    httpsOnly: true
    siteConfig: {
      linuxFxVersion: 'Python|3.12'
      appSettings: []
    }
  }
}

resource functionAppSettings 'Microsoft.Web/sites/config@2023-12-01' = {
  parent: functionApp
  name: 'appsettings'
  properties: {
    AzureWebJobsStorage: 'DefaultEndpointsProtocol=https;AccountName=${storage.name};AccountKey=${storage.listKeys().keys[0].value};EndpointSuffix=core.windows.net'
    FUNCTIONS_EXTENSION_VERSION: '~4'
    FUNCTIONS_WORKER_RUNTIME: 'python'
    CosmosDBConnection: cosmos.listConnectionStrings().connectionStrings[0].connectionString
    GATEWAY_API_KEY: gatewayApiKey
    DB_NAME: databaseName
  }
}

// --- Static Web Apps（WebUI のホスティング） --------------------------
resource staticWebApp 'Microsoft.Web/staticSites@2023-12-01' = {
  name: staticWebAppName
  location: staticWebAppLocation
  sku: {
    name: 'Free'
    tier: 'Free'
  }
  properties: {
    provider: 'GitHub'
  }
}

output functionsUrl string = 'https://${functionApp.properties.defaultHostName}'
output cosmosEndpoint string = cosmos.properties.documentEndpoint
output functionsAppName string = functionApp.name
output staticWebAppName string = staticWebApp.name
