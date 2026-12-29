import {
  parseAsArrayOf,
  parseAsBoolean,
  parseAsInteger,
  parseAsStringLiteral,
} from "nuqs"
import { keys } from "remeda"
import type { EOrder } from "@/client"
import { ORDER_BY } from "@/features/maps/utils/constants"

export const parseFilterOption = <Options extends Record<string, unknown>>(
  options: Options,
) => parseAsStringLiteral([...keys(options)])

export const listFilterParsers = (defaultOrder: EOrder) => ({
  page: parseAsInteger.withDefault(1),
  order: parseFilterOption(ORDER_BY).withDefault(defaultOrder),
})

export const mapFilterParsers = (defaultOrder: EOrder) => ({
  ...listFilterParsers(defaultOrder),
  categories: parseAsArrayOf(parseAsInteger, ",").withDefault([]),
  matchAnyCategory: parseAsBoolean.withDefault(true),
})
