import { Button } from "@/components/ui/button"
import { Input } from "@/components/ui/input"
import { Label } from "@/components/ui/label"
import {
  AchievementEditorError,
  uploadGraphCover,
  type AchievementCoverTarget,
} from "@/features/achievement-editor/api"
import { getEditorCoverUrl } from "@/features/achievement-editor/utils"
import { cn } from "@/lib/utils"
import { useMutation } from "@tanstack/react-query"
import { ImageIcon, Upload } from "lucide-react"
import { useId, useRef, useState } from "react"

const maxFileSize = 2 * 1024 * 1024

function validateFile(file: File) {
  if (file.type ? file.type !== "image/png" : !file.name.toLowerCase().endsWith(".png")) {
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

const CoverEditor = ({ kind, contextId, id, coverRevision, onUploaded }: Props) => {
  const inputId = useId()
  const input = useRef<HTMLInputElement>(null)
  const [file, setFile] = useState<File>()
  const [preview, setPreview] = useState<{ source: string; status: "loaded" | "unavailable" }>()
  const { error, isPending, isSuccess, mutate, reset } = useMutation({
    mutationKey: ["achievement-cover", contextId],
    mutationFn: (nextFile: File) => uploadGraphCover({ contextId, kind, id }, nextFile),
    onSuccess: () => {
      onUploaded(id, Date.now())
      setFile(undefined)

      if (input.current) {
        input.current.value = ""
      }
    },
  })

  const source = getEditorCoverUrl(kind, id, coverRevision)
  const previewStatus = preview?.source === source ? preview.status : undefined
  const fileError = file && validateFile(file)
  const uploadError =
    kind === "achievement" && error instanceof AchievementEditorError && error.status === 403
      ? "Only ranking team members and managers can upload achievement covers."
      : error?.message
  const message = fileError ?? uploadError
  const hintId = `${inputId}-hint`
  const messageId = `${inputId}-message`

  return (
    <section aria-labelledby={inputId} className="space-y-2 rounded-md border p-3">
      <div className="flex items-center gap-3">
        <div className="bg-muted text-muted-foreground relative grid size-11 shrink-0 place-items-center overflow-hidden rounded-md border">
          <ImageIcon aria-hidden className="size-4" />
          <img
            key={source}
            src={source}
            alt="Cover preview"
            onLoad={() => setPreview({ source, status: "loaded" })}
            onError={() => setPreview({ source, status: "unavailable" })}
            className={cn("absolute inset-0 size-full object-cover", previewStatus !== "loaded" && "invisible")}
          />
        </div>
        <div className="min-w-0">
          <Label id={inputId} htmlFor={`${inputId}-file`} className="text-xs">
            Cover image
          </Label>
          <p id={hintId} className="text-muted-foreground text-xs">
            {previewStatus === "unavailable" && "No cover available. "}Square PNG up to 1024 px and 2 MiB.
          </p>
        </div>
      </div>
      <div className="flex min-w-0 gap-2">
        <Input
          ref={input}
          id={`${inputId}-file`}
          type="file"
          accept="image/png,.png"
          aria-describedby={message ? `${hintId} ${messageId}` : hintId}
          aria-invalid={Boolean(fileError)}
          disabled={isPending}
          className="h-8 px-2 text-xs file:h-6 file:pr-1 file:text-xs md:text-xs"
          onChange={(event) => {
            setFile(event.currentTarget.files?.[0])
            reset()
          }}
        />
        <Button
          type="button"
          size="sm"
          variant="outline"
          disabled={!file || Boolean(fileError) || isPending}
          onClick={() => file && mutate(file)}
        >
          <Upload className="size-3.5" /> {isPending ? "Uploading…" : "Upload"}
        </Button>
      </div>
      {message && (
        <p id={messageId} role="alert" className="text-destructive text-xs">
          {message}
        </p>
      )}
      {isSuccess && (
        <p role="status" className="text-muted-foreground text-xs">
          Cover uploaded.
        </p>
      )}
    </section>
  )
}

export const AchievementCover = (props: Props) => (
  <CoverEditor key={`${props.contextId}-${props.kind}-${props.id}`} {...props} />
)
