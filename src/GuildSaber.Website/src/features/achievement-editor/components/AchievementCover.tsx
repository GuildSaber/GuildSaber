import { useMutation } from "@tanstack/react-query"
import { LoaderCircle, Upload, X } from "lucide-react"
import { useId, useRef, useState } from "react"
import { uploadAchievementCover, uploadAchievementLineCover } from "@/client"
import Image from "@/components/Image"
import { Button } from "@/components/ui/button"
import {
  Field,
  FieldContent,
  FieldDescription,
  FieldError,
  FieldTitle,
} from "@/components/ui/field"
import { Input } from "@/components/ui/input"
import {
  AchievementEditorError,
  requireSuccess,
  type AchievementCoverTarget,
} from "@/features/achievement-editor/api"
import { getEditorCoverUrl } from "@/features/achievement-editor/utils/achievementDisplay"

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

  const clearFile = () => {
    setFile(undefined)

    if (input.current) {
      input.current.value = ""
    }
  }

  const { error, isPending, isSuccess, mutate, reset } = useMutation({
    mutationKey: ["achievement-cover", contextId],
    mutationFn: async (nextFile: File) => {
      const options = { body: { file: nextFile }, retry: 0 }
      const path = { contextId: String(contextId) }

      const result =
        kind === "achievement"
          ? await uploadAchievementCover({
              ...options,
              path: { ...path, achievementId: String(id) },
            })
          : await uploadAchievementLineCover({
              ...options,
              path: { ...path, lineId: String(id) },
            })

      requireSuccess(result)
    },
    onSuccess: () => {
      onUploaded(id, Date.now())
      clearFile()
    },
  })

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
    <Field aria-labelledby={inputId} className="gap-2 border-t pt-3">
      <div className="flex items-center gap-2">
        <Image
          src={getEditorCoverUrl(kind, id, coverRevision)}
          alt="Cover preview"
          className="size-11 rounded-md border object-cover"
        />
        <FieldContent className="min-w-0 gap-1">
          <FieldTitle id={inputId}>Cover image</FieldTitle>
          <FieldDescription id={hintId} className="text-xs">
            Square PNG, up to 1024 px and 2 MiB.
          </FieldDescription>
        </FieldContent>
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
          className="max-lg:h-10"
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
            className="max-lg:size-10"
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
              className="max-lg:h-10"
              aria-busy={isPending}
              disabled={isPending}
              onClick={() => mutate(file)}
            >
              {isPending ? (
                <LoaderCircle className="animate-spin" />
              ) : (
                <Upload />
              )}
              Upload now
            </Button>
          )}
        </div>
      )}
      <FieldError id={messageId} className="text-xs">
        {message}
      </FieldError>
      {isSuccess && (
        <FieldDescription role="status" className="text-xs">
          Cover uploaded.
        </FieldDescription>
      )}
    </Field>
  )
}

export const AchievementCover = (props: Props) => (
  <CoverEditor
    key={`${props.contextId}-${props.kind}-${props.id}`}
    {...props}
  />
)
