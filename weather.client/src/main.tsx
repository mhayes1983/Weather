import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import './index.css'
import App from './App.tsx'
import { getDynamicColors, startAppBridge } from './appBridge'
import { applyTheme, loadTheme } from './theme'

applyTheme(loadTheme())

function render() {
  createRoot(document.getElementById('root')!).render(
    <StrictMode>
      <App />
    </StrictMode>,
  )
}

if (import.meta.env.MODE === 'app') {
  void startAppBridge().then(async () => {
    // Material You colours, for Auto only. Without them the page keeps its own.
    try {
      const { applyDynamicColors, dynamicColorCss } = await import('./dynamicColors')
      applyDynamicColors(dynamicColorCss(await getDynamicColors()))
    } catch {
      // The app's own colours are fine.
    }

    render()
  }, () => {
    document.getElementById('root')!.textContent = "The app couldn't start. Close it and try again."
  })
} else {
  render()
}
