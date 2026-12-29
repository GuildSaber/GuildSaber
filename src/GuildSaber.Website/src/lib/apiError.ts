import { isNonNullish, isPlainObject, isString } from "remeda"

export class ApiError extends Error {
  readonly status?: number

  constructor(response: Response | undefined, cause: unknown) {
    super(
      response
        ? `Request failed (HTTP ${response.status}).`
        : "Could not reach the server.",
      { cause },
    )
    this.status = response?.status
  }
}

export const requireApiData = <T>({
  data,
  response,
  error,
}: {
  data?: T
  response?: Response
  error?: unknown
}) => {
  if (!isNonNullish(data)) {
    throw new ApiError(response, error)
  }

  return data
}

export const apiErrorMessage = (error: unknown, fallback: string) => {
  if (!isPlainObject(error)) {
    return fallback
  }

  if (isPlainObject(error.errors)) {
    const message = Object.values(error.errors)
      .flat()
      .filter(isString)
      .join(" ")
      .trim()

    if (message) {
      return message
    }
  }

  return isString(error.detail) && error.detail.trim() ? error.detail : fallback
}
