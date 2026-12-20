import type { ComponentProps } from "react"
import { Bell } from "lucide-react"
import SidebarButton from "@/components/SideBar/SidebarButton"
import { UnreadBadge } from "@/features/notifications/components/UnreadBadge"

interface Props extends ComponentProps<"button"> {
  count: number
}

const NotificationButton = ({ count, ...props }: Props) => (
  <SidebarButton type="button" {...props}>
    <Bell className="size-6" aria-hidden />
    <span className="mr-auto">Notifications</span>
    <UnreadBadge count={count} />
  </SidebarButton>
)

export default NotificationButton
