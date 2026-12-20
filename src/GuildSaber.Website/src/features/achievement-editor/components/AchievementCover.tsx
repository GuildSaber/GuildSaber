import { useMutation } from "@tanstack/react-query"
import { ImageIcon, Upload, X } from "lucide-react"
import { useId, useRef, useState } from "react"
import { Button } from "@/components/ui/button"
import { Input } from "@/components/ui/input"
import {
  AchievementEditorError,
  uploadGraphCover,
  type AchievementCoverTarget,
} from "@/features/achievement-editor/api"
import { getEditorCoverUrl } from "@/features/achievement-editor/utils/achievementDisplay"
import { cn } from "@/lib/utils"

const maxFileSize = 2 * 1024 * 1024

function validateFile(file: File) {
  if (
    file.type
      ? file.type !== "image/png"
      : !file.name.toLowerCase().endsWith(".png")
  ) {
    return "Choose a PNG image."
  }

  if (file.size > maxFileSize) {
    return "Choose a PNG no larger than 2 MiB."
  }

  if (!file.size) {
    return "The selected file is empty. Choose a PNG image."
  }
}

interface Props extends AchievementCoverTarget {
  coverRevision?: number
  onUploaded: (id: number, revision: number) => void
}

const CoverEditor = ({
  kind,
  contextId,
  id,
  coverRevision,
  onUploaded,
}: Props) => {
  const inputId = useId()
  const input = useRef<HTMLInputElement>(null)
  const [file, setFile] = useState<File>()
  const [preview, setPreview] = useState<{
    source: string
    status: "loaded" | "unavailable"
  }>()
  const clearFile = () => {
    setFile(undefined)

    if (input.current) {
      input.current.value = ""
    }
  }

  const { error, isPending, isSuccess, mutate, reset } = useMutation({
    mutationKey: ["achievement-cover", contextId],
    mutationFn: (nextFile: File) =>
      uploadGraphCover({ contextId, kind, id }, nextFile),
    onSuccess: () => {
      onUploaded(id, Date.now())
      clearFile()
    },
  })

  const source = getEditorCoverUrl(kind, id, coverRevision)
  const previewStatus = preview?.source === source ? preview.status : undefined
  const fileError = file && validateFile(file)
  const uploadError =
    kind === "achievement" &&
    error instanceof AchievementEditorError &&
    error.status === 403
      ? "Only ranking team members and managers can upload achievement covers."
      : error?.message
  const message = fileError ?? uploadError
  const hintId = `${inputId}-hint`
  const messageId = `${inputId}-message`

  return (
    <section aria-labelledby={inputId} className="space-y-2 border-t pt-3">
      <div className="flex items-center gap-2">
        <div className="relative grid size-11 shrink-0 place-items-center overflow-hidden rounded-md border bg-muted text-muted-foreground">
          <ImageIcon aria-hidden className="size-4" />
          <img
            key={source}
            src={source}
            alt="Cover preview"
            onLoad={() => setPreview({ source, status: "loaded" })}
            onError={() => setPreview({ source, status: "unavailable" })}
            className={cn(
              "absolute inset-0 size-full object-cover",
              previewStatus !== "loaded" && "invisible",
            )}
          />
        </div>
        <div className="min-w-0 flex-1">
          <h3 id={inputId} className="text-sm font-semibold">
            Cover image
          </h3>
          <p id={hintId} className="text-xs text-muted-foreground">
            Square PNG, up to 1024 px and 2 MiB.
          </p>
        </div>
        <Input
          ref={input}
          type="file"
          accept="image/png,.png"
          aria-label="Cover image"
          disabled={isPending}
          className="hidden"
          onChange={(event) => {
            setFile(event.currentTarget.files?.[0])
            reset()
          }}
        />
        <Button
          type="button"
          size="sm"
          variant="outline"
          aria-label="Choose cover image"
          aria-describedby={message ? `${hintId} ${messageId}` : hintId}
          disabled={isPending}
          onClick={() => input.current?.click()}
        >
          Choose
        </Button>
      </div>
      {file && (
        <div className="flex min-w-0 items-center gap-1">
          <span className="min-w-0 flex-1 truncate text-xs" title={file.name}>
            {file.name}
          </span>
          <Button
            type="button"
            size="icon-sm"
            variant="ghost"
            aria-label="Clear selected image"
            disabled={isPending}
            onClick={() => {
              clearFile()
              reset()
            }}
          >
            <X />
          </Button>
          {!fileError && (
            <Button
              type="button"
              size="sm"
              variant="secondary"
              disabled={isPending}
              onClick={() => mutate(file)}
            >
              <Upload /> {isPending ? "Uploading…" : "Upload now"}
            </Button>
          )}
        </div>
      )}
      {message && (
        <p id={messageId} role="alert" className="text-xs text-destructive">
          {message}
        </p>
      )}
      {isSuccess && (
        <p role="status" className="text-xs text-muted-foreground">
          Cover uploaded.
        </p>
      )}
    </section>
  )
}

export const AchievementCover = (props: Props) => (
  <CoverEditor
    key={`${props.contextId}-${props.kind}-${props.id}`}
    {...props}
  />
)
