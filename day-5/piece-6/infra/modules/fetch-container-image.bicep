// Reads the image the container app runs right now, so "azd provision" (re-run by every "azd up") keeps it
// instead of putting the placeholder back. On the very first provision the app doesn't exist: exists = false.
param exists bool
param name string

resource existingApp 'Microsoft.App/containerApps@2024-03-01' existing = if (exists) {
  name: name
}

output containers array = exists ? existingApp!.properties.template.containers : []
