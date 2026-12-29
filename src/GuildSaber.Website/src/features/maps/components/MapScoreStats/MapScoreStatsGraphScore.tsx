import { useId, useMemo } from "react"
import { Area, AreaChart, CartesianGrid, XAxis, YAxis } from "recharts"
import type { ScoreStatistics } from "@/client"
import {
  ChartContainer,
  ChartTooltip,
  ChartTooltipContent,
  type ChartConfig,
} from "@/components/ui/chart"
import {
  accuracyGraph,
  type AccuracySample,
} from "@/features/maps/utils/scoreStatistics"
import { formatTime } from "@/utils/time"

interface Props {
  data: ScoreStatistics
}

const chartConfig = {
  accuracy: {
    label: "Accuracy",
    color: "var(--chart-1)",
  },
} satisfies ChartConfig

const formatPercentTick = (value: number) => `${value.toFixed(0)}%`

const formatTooltipLabel = (
  _: unknown,
  payload: ReadonlyArray<{ payload?: AccuracySample }>,
) => {
  const time = payload.at(0)?.payload?.time

  return typeof time === "number" ? formatTime(time, "milliseconds") : null
}

const renderTooltipValue = (
  value: unknown,
  _name: unknown,
  item: { color?: string },
) => (
  <div className="flex w-full items-center justify-between gap-3">
    <span className="flex items-center gap-1.5 text-muted-foreground">
      <span
        className="size-2 shrink-0 rounded-full"
        style={{ backgroundColor: item.color }}
      />
      Accuracy
    </span>
    <span className="font-mono font-medium text-foreground tabular-nums">
      {Number(value).toFixed(1)}%
    </span>
  </div>
)

export const MapScoreStatsGraphScore = ({ data: statistics }: Props) => {
  const {
    winTracker,
    scoreGraphTracker: { graph },
  } = statistics

  const gradientId = useId()

  const durationSeconds = Number(winTracker.endTime)

  const data = useMemo(
    () => accuracyGraph(graph, durationSeconds),
    [graph, durationSeconds],
  )

  if (!data) {
    return (
      <p className="self-center text-center text-xs text-muted-foreground">
        Accuracy chart unavailable.
      </p>
    )
  }

  return (
    <ChartContainer
      config={chartConfig}
      className="aspect-auto h-40 w-full min-w-0 self-center sm:h-48"
    >
      <AreaChart
        data={data.points}
        margin={{ left: 0, right: 8, top: 8, bottom: 0 }}
        aria-label="Accuracy over time"
      >
        <defs>
          <linearGradient id={gradientId} x1="0" y1="0" x2="0" y2="1">
            <stop
              offset="5%"
              stopColor="var(--color-accuracy)"
              stopOpacity={0.4}
            />
            <stop
              offset="95%"
              stopColor="var(--color-accuracy)"
              stopOpacity={0}
            />
          </linearGradient>
        </defs>

        <CartesianGrid vertical={false} />

        <XAxis
          dataKey="time"
          type="number"
          domain={[0, durationSeconds]}
          tickFormatter={(time: number) => formatTime(time)}
          tickLine={false}
          axisLine={false}
          fontSize={10}
        />

        <YAxis
          domain={[data.lowerBound, 100]}
          allowDecimals={false}
          tickFormatter={formatPercentTick}
          tickLine={false}
          axisLine={false}
          fontSize={10}
          width={36}
        />

        <ChartTooltip
          cursor
          content={
            <ChartTooltipContent
              formatter={renderTooltipValue}
              labelFormatter={formatTooltipLabel}
              labelClassName="text-sm font-semibold"
            />
          }
        />

        <Area
          dataKey="accuracy"
          type="monotone"
          stroke="var(--color-accuracy)"
          strokeWidth={1.5}
          fill={`url(#${gradientId})`}
          dot={false}
          activeDot={{ r: 3 }}
          isAnimationActive={false}
        />
      </AreaChart>
    </ChartContainer>
  )
}
