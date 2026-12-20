import { cn } from "@/lib/utils"

interface Props {
  src: string
  className: string
}

const HeaderBackdrop = ({ src, className }: Props) => (
  <div
    aria-hidden
    className={cn(
      "pointer-events-none absolute inset-x-0 top-0 -z-10 overflow-hidden opacity-20 dark:opacity-25",
      className,
    )}
  >
    <div
      className="absolute -inset-12 bg-size-[100%_100%] blur-2xl saturate-200 sm:blur-3xl"
      style={{ backgroundImage: `url("${src}")` }}
    />
  </div>
)

export default HeaderBackdrop
