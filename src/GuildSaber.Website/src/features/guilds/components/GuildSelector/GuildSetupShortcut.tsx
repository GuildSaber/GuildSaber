import { Button } from "@/components/ui/button"
import { Compass } from "lucide-react"
import { Link } from "react-router"

interface Props {
  onSelect: () => void
}

const GuildSetupShortcut = ({ onSelect }: Props) => (
  <Button asChild variant="ghost" className="h-11 justify-start max-lg:gap-1.5 max-lg:px-2 lg:w-full">
    <Link to="/auth" onClick={onSelect}>
      <Compass aria-hidden />

      <span>
        Join<span className="max-lg:sr-only"> a guild</span>
      </span>
    </Link>
  </Button>
)

export default GuildSetupShortcut
