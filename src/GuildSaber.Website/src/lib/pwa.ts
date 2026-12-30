import { toast } from "sonner"
import { create } from "zustand"

declare global {
  interface WindowEventMap {
    beforeinstallprompt: Event & { prompt: () => Promise<unknown> }
    appinstalled: Event
  }
}

interface InstallState {
  install?: () => void
}

export const useAppInstall = create<InstallState>(() => ({}))

export const listenForAppInstall = () => {
  const clearPrompt = () => useAppInstall.setState({ install: undefined })

  window.addEventListener("beforeinstallprompt", (event) => {
    event.preventDefault()
    useAppInstall.setState({
      install: () => {
        clearPrompt()
        void event
          .prompt()
          .catch(() => toast.error("Could not install GuildSaber."))
      },
    })
  })
  window.addEventListener("appinstalled", clearPrompt)
}
