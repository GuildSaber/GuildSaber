import { createFileRoute, useLocation } from "@tanstack/react-router"
import { ArrowUp } from "lucide-react"
import { type ReactNode, useEffect } from "react"
import { Button } from "@/components/ui/button"
import { Card, CardContent } from "@/components/ui/card"

const PRIVACY_EMAIL = "privacy@guildsaber.com"

const sections = {
  controller: "Who runs GuildSaber",
  data: "Accounts and data sources",
  "public-data": "Who can see your data",
  "automated-processing": "Guild admission and rankings",
  retention: "What stays and what gets deleted",
  cookies: "Cookies and browser storage",
  mod: "The Beat Saber mod",
  recipients: "Providers and transfers",
  purposes: "Purposes and legal bases",
  security: "Security",
  rights: "Your rights and requests",
  children: "Children",
  changes: "Changes to this policy",
}

interface SectionProps {
  id: keyof typeof sections
  children: ReactNode
}

const Section = ({ id, children }: SectionProps) => (
  <section aria-labelledby={id} className="space-y-4 leading-7">
    <h2
      className="scroll-mt-6 text-2xl font-semibold tracking-tight text-balance"
      id={id}
      tabIndex={-1}
    >
      {sections[id]}
    </h2>
    {children}
  </section>
)

interface EntryProps {
  label: string
  children: ReactNode
}

const Entry = ({ label, children }: EntryProps) => (
  <div className="grid gap-1 py-4 first:pt-0 last:pb-0 sm:grid-cols-[12rem_minmax(0,1fr)] sm:gap-6">
    <dt className="font-medium">{label}</dt>
    <dd className="space-y-3 text-foreground/85">{children}</dd>
  </div>
)

interface ExternalLinkProps {
  href: string
  children: ReactNode
}

const ExternalLink = ({ href, children }: ExternalLinkProps) => (
  <a
    className="text-foreground underline decoration-primary underline-offset-4"
    href={href}
    rel="noreferrer"
    target="_blank"
  >
    {children}
  </a>
)

const PrivacyEmail = () => (
  <a
    className="text-foreground underline decoration-primary underline-offset-4"
    href={`mailto:${PRIVACY_EMAIL}`}
  >
    {PRIVACY_EMAIL}
  </a>
)

const PrivacyPolicy = () => {
  const hash = useLocation({ select: (location) => location.hash })

  useEffect(() => {
    const heading = document.getElementById(hash)

    if (heading instanceof HTMLHeadingElement) {
      heading.focus({ preventScroll: true })
    }
  }, [hash])

  return (
    <main className="mx-auto w-full max-w-3xl pt-6 pb-24 wrap-anywhere md:pt-12 lg:pb-12">
      <article className="space-y-10 [&_a]:scroll-mb-24">
        <header className="space-y-4">
          <h1 className="text-4xl font-bold tracking-tight">Privacy policy</h1>
          <p className="text-sm text-muted-foreground">
            Last updated <time dateTime="2026-12-18">18 December 2026</time>
          </p>
          <p className="text-lg leading-8">
            GuildSaber is a public ranking service. Anyone can see your profile,
            linked game and Discord IDs, active guild memberships and scores. We
            keep your Cube Community sign-in ID off your public profile.
          </p>
          <p className="leading-7">
            For a copy of your data, a correction or account deletion, email{" "}
            <PrivacyEmail />. You can also{" "}
            <a
              className="underline decoration-primary underline-offset-4"
              href="#rights"
            >
              read about your rights
            </a>
            .
          </p>
        </header>

        <Card className="border py-4">
          <CardContent className="px-4 sm:px-6">
            <nav aria-labelledby="contents">
              <h2
                className="scroll-mt-6 font-semibold"
                id="contents"
                tabIndex={-1}
              >
                Contents
              </h2>
              <ul className="mt-2 grid gap-x-6 text-sm sm:grid-cols-2">
                {Object.entries(sections).map(([id, title]) => (
                  <li key={id}>
                    <a
                      className="flex min-h-11 items-center decoration-primary underline-offset-4 hover:underline focus-visible:underline"
                      href={`#${id}`}
                    >
                      {title}
                    </a>
                  </li>
                ))}
              </ul>
            </nav>
          </CardContent>
        </Card>

        <Section id="controller">
          <p>
            Kuurama operates GuildSaber from France and is the data controller
            for its website, API, official game mod, Discord bot and open-source
            project. You can reach the operator at <PrivacyEmail />. GuildSaber
            has no appointed data protection officer.
          </p>
          <p>
            GuildSaber does not sell or rent personal data or use it for
            advertising.
          </p>
        </Section>

        <Section id="data">
          <h3 className="font-semibold">Signing in with Cube Community</h3>
          <p>
            You can browse public rankings without signing in. To sign in, you
            need a Cube Community account with at least one verified BeatLeader
            or ScoreSaber link. Without either link, GuildSaber cannot create a
            player or start a session. GuildSaber only needs a Discord link for
            Discord features.
          </p>
          <p>
            When you sign in or choose <strong>Refresh linked accounts</strong>,
            Cube Community shares your account ID, profile name, avatar and{" "}
            <ExternalLink href="https://cube.community/developers/sign-in/scopes-and-claims">
              verified account links
            </ExternalLink>
            . These can include BeatLeader, ScoreSaber, Steam, Meta/Oculus and
            Discord IDs. GuildSaber uses the Cube Community ID to find your
            player, update your profile and add new links. When you link
            BeatLeader, we also check its main scoring account, linked platforms
            including Quest, country and headset information.
          </p>
          <p>
            When a sign-in or refresh succeeds, the bot uses the Discord ID Cube
            Community verified. If another player had that ID, they lose the
            link. Their scores, memberships and permissions stay with them. A
            link missing from a later sign-in is not automatically removed.
            Contact us if a link needs correcting.
          </p>
          <p>
            GuildSaber never receives your provider password. It discards Cube
            Community tokens after sign-in and uses its own session. Signing out
            of GuildSaber leaves your Cube Community session alone.
          </p>
          <h3 className="font-semibold">Other information we collect</h3>
          <dl className="divide-y">
            <Entry label="Gameplay">
              BeatLeader and ScoreSaber provide scores, maps, ranks, modifiers,
              combo, misses, bad cuts, times and equipment details. Depending on
              the provider, these can include accuracy, pauses, jump distance,
              height, head position and score progression. GuildSaber can also
              import historical rankings and score decisions from its earlier
              service.
            </Entry>
            <Entry label="Guild activity">
              We record memberships, role changes, applications, optional
              introductions and reviews. For kicks, bans and lifted bans, we
              record the player, moderator, time and any reason. We keep
              notifications and their read status. We also save your chosen
              achievements and lines and their order on your card for each
              ranking context.
            </Entry>
            <Entry label="Maps and artwork">
              BeatSaver and ranking providers supply map IDs, hashes, versions,
              song details, artwork and creator names. Guild editors can upload
              logos, banners and covers. We record map proposals, comments,
              votes, boosts, reviews, the players involved and the dates of
              these actions.
            </Entry>
            <Entry label="Discord">
              The bot uses Discord user, server, channel and role IDs to handle
              commands and manage achievement roles. When you use{" "}
              <code>/flex</code>, it saves your points, ranks and earned
              achievements with the date, player, guild and context so it can
              show changes next time.
            </Entry>
            <Entry label="Connections">
              Our servers and Cloudflare process IP addresses, timestamps,
              requested URLs, HTTP metadata, response status and security
              signals. For signed-in sessions we record the session ID, issue
              and expiry times, validity, browser name and version, and
              operating platform.
            </Entry>
            <Entry label="Contact and contributions">
              We use your email address and message to answer enquiries. If you
              contribute on GitHub, we receive the public profile, contribution
              and attribution details you share there.
            </Entry>
          </dl>
        </Section>

        <Section id="public-data">
          <dl className="divide-y">
            <Entry label="Public profiles">
              Anyone can use the website or API to see your player ID, name,
              avatar, country, creation date, headset, platform, manager status,
              subscription tier, linked game and Discord IDs, active guilds,
              roles, scores, performance statistics and progress. Anyone with a
              linked platform or Discord ID can use it to look up your player.
              The API does not publish your Cube Community sign-in ID or its
              verification records.
            </Entry>
            <Entry label="Achievements">
              Choosing which achievements or lines appear on your card changes
              the display. Other visible achievements remain available through
              the API. For achievements hidden until earned, the details shown
              depend on what the viewer has earned. Authorised guild editors can
              see the full configuration.
            </Entry>
            <Entry label="Applications and moderation">
              Guild reviewers can see your pending application and introduction,
              including through the bot. Guild leaders can see bans and
              moderation history. Authorised service operators can access these
              records to administer the service. Your inbox is available to you
              and authorised clients acting for you. It includes decisions and
              any reasons shared with you.
            </Entry>
            <Entry label="Discord commands">
              You can choose a private or public response for <code>/me</code>{" "}
              and <code>/progress</code>. <code>/flex</code> posts your progress
              in the channel and can add or remove achievement roles.
            </Entry>
            <Entry label="Map requests">
              Only the author can view a draft through the service. Once
              submitted, the proposal, author, comments, voter IDs, choices,
              vote times, review decisions and published reasons are public. The
              queue shows total votes and boosts. Guild artwork and map
              metadata, including creator names, are public too.
            </Entry>
            <Entry label="Open source">
              The{" "}
              <ExternalLink href="https://github.com/GuildSaber/GuildSaber">
                GuildSaber repository
              </ExternalLink>{" "}
              is public. Issues, pull requests, discussions, reviews and commits
              can identify you. Git commits can include the name and email
              address configured in your Git client.
            </Entry>
          </dl>
          <p>
            Other people can copy, index or archive public information outside
            GuildSaber’s control.
          </p>
        </Section>

        <Section id="automated-processing">
          <p>
            If a guild sets BeatLeader requirements, GuildSaber checks your
            BeatLeader rank, performance points, play count or time since your
            first score against the guild’s limits. A missing BeatLeader link or
            an unmet limit prevents joining or applying. Guilds without these
            limits skip that check. Eligible players join directly unless the
            guild requires an application, in which case a person reviews it.
            Joining a guild adds you to its ranking contexts.
          </p>
          <p>
            Each guild context sets rules for converting scores and passes into
            ranks, points, experience (XP), achievements and eligibility for
            Discord roles. A map’s XP preview is an estimate. Progress can
            change when scores, moderation decisions or rules change. These
            calculations affect participation in GuildSaber. If a result seems
            wrong, email <PrivacyEmail /> with the guild, context and relevant
            score or decision.
          </p>
        </Section>

        <Section id="retention">
          <dl className="divide-y">
            <Entry label="Signing out">
              Signing out invalidates the GuildSaber session. We keep the
              session record and browser details until account deletion. To
              prevent a repeated sign-in or an outdated Discord transfer, we
              record a used ticket’s ID, Cube Community ID, optional Discord ID
              and issue and expiry times. These records are separate from your
              player. The next successful sign-in or link refresh after expiry
              clears them.
            </Entry>
            <Entry label="Withdrawing an application">
              Withdrawing deletes the pending application and introduction.
              Earlier reviews, including introductions, reviewer, decision, time
              and any refusal reason, stay on record.
            </Entry>
            <Entry label="Leaving a guild">
              Leaving or being removed clears your guild roles, context
              memberships, ranked scores, points, achievement progress and card
              choices in that guild. We keep your underlying scores and the
              guild’s decisions about them. Membership status and dates,
              reviewed applications, moderation history and inbox notices stay
              on record for administration and disputes. They have no automatic
              expiry.
            </Entry>
            <Entry label="Map requests">
              You can delete private drafts. Withdrawing a submitted proposal
              keeps its text, votes and reviews in the ranking history. We keep
              a boost allocation until you release or move it or the request
              closes.
            </Entry>
            <Entry label="Deleting your account">
              <p>
                We keep your profile, linked accounts, scores and progression
                while your account exists. To request deletion, email{" "}
                <PrivacyEmail />. Account deletion removes these records,
                sessions, memberships, your applications, inbox, moderation
                entries involving you, votes and boosts from the main database.
              </p>
              <p>
                Your name is unlinked from proposals and reviews, but their text
                can remain, including in unpublished drafts. If you included
                personal information in text or artwork, point us to it so we
                can review it. We may need to keep limited information for a
                legal obligation, a dispute or an abuse investigation.
              </p>
            </Entry>
            <Entry label="Discord history">
              The bot stores <code>/flex</code> snapshots separately. Each new
              post keeps the latest 20 snapshots per player, guild and context.
              They have no time limit and require separate removal when an
              account is deleted. Messages already posted in Discord follow the
              channel’s moderation and deletion rules.
            </Entry>
            <Entry label="Network logs">
              Cloudflare keeps security events and analytics for the period set
              by GuildSaber’s service plan. GuildSaber does not export those
              logs to another log storage service.
            </Entry>
            <Entry label="Correspondence and Git history">
              We keep privacy correspondence as long as needed to answer and
              document the request. Contributions and attribution can remain for
              the life of the repository and in independent copies. We assess
              requests concerning this history in light of privacy rights,
              attribution and repository integrity.
            </Entry>
          </dl>
        </Section>

        <Section id="cookies">
          <p>
            The website uses cookies for sign-in and security and local storage
            to remember your choices. Blocking necessary cookies can prevent
            sign-in. We use no advertising or optional analytics cookies.
          </p>
          <dl className="divide-y">
            <Entry label="GuildSaber session">
              <code>__Host-GuildSaber.Session</code> keeps you signed in for up
              to seven days. Signing out or invalidating a session ends access
              earlier.
            </Entry>
            <Entry label="Sign-in checks">
              <code>__Host-GuildSaber.CubeCommunity</code> holds a protected
              ticket valid for five minutes. We clear the cookie when sign-in
              finishes. Temporary correlation and nonce cookies protect the
              redirect and expire after fifteen minutes if unused.
            </Entry>
            <Entry label="Cloudflare">
              Security cookies can distinguish legitimate requests and remember
              completed challenges. Their lifetimes depend on the feature, as
              listed in{" "}
              <ExternalLink href="https://developers.cloudflare.com/fundamentals/reference/policies-compliances/cloudflare-cookies/">
                Cloudflare’s cookie documentation
              </ExternalLink>
              .
            </Entry>
            <Entry label="Local preferences">
              <code>theme</code> saves the colour theme. <code>replay</code>{" "}
              saves only your choice of replay viewer. <code>guilds</code>{" "}
              remembers the selected guild and last context in each guild. These
              choices persist until changed or cleared in your browser. Signing
              out on the website also resets the guild and context choices.
            </Entry>
          </dl>
        </Section>

        <Section id="mod">
          <p>
            <strong>Even without a GuildSaber account,</strong> the mod sends
            your game platform ID to the selected API server when it starts or
            you switch servers. It checks whether the ID belongs to a player.
            This lookup does not create an account. When you have a player and
            select a map in a guild context, the mod can send the map hash,
            player ID and context to retrieve ranked scores and estimated XP.
          </p>
          <p>
            If you choose a custom server, its operator receives these requests
            and sets its own data practices. Choose a server you trust. A custom
            address starting with <code>http://</code> sends requests without
            transport encryption.
          </p>
          <p>
            The mod saves the selected server, custom address, card settings,
            guild and last context per guild on your device. Downloaded
            playlists stay in your game installation. Daily play time and XP
            changes by player, context and category survive restarts until the
            next local day the mod runs or you select{" "}
            <strong>Reset session</strong>. Resetting keeps the XP you earned on
            GuildSaber.
          </p>
        </Section>

        <Section id="recipients">
          <dl className="divide-y">
            <Entry label="Hosting and security">
              <ExternalLink href="https://www.ovhcloud.com/fr/terms-and-conditions/privacy-policy/">
                OVHcloud
              </ExternalLink>{" "}
              hosts GuildSaber’s server and database in France.{" "}
              <ExternalLink href="https://www.cloudflare.com/privacypolicy/">
                Cloudflare
              </ExternalLink>{" "}
              provides DNS, proxies traffic and processes network data for
              security and service metrics.
            </Entry>
            <Entry label="Sign-in and game services">
              Your browser visits{" "}
              <ExternalLink href="https://cube.community/legal/privacy-policy">
                Cube Community
              </ExternalLink>{" "}
              to sign in. GuildSaber sends player or map identifiers to{" "}
              <ExternalLink href="https://beatleader.com/privacy">
                BeatLeader
              </ExternalLink>
              ,{" "}
              <ExternalLink href="https://scoresaber.com/legal/privacy">
                ScoreSaber
              </ExternalLink>{" "}
              and{" "}
              <ExternalLink href="https://beatsaver.com/policy/privacy">
                BeatSaver
              </ExternalLink>{" "}
              to retrieve profiles, scores or maps.{" "}
              <ExternalLink href="https://discord.com/privacy">
                Discord
              </ExternalLink>{" "}
              processes bot interactions, responses and role updates.
            </Entry>
            <Entry label="Viewers and images">
              Your browser sends the score ID to BeatLeader Replay or ChroViewer
              when you open a replay. ArcViewer on GitHub Pages receives the map
              ID, mode and difficulty when you open a map preview. Your browser
              or mod may load avatars, covers, guild artwork or flags directly
              from image hosts, including{" "}
              <ExternalLink href="https://www.jsdelivr.com/terms/privacy-policy">
                jsDelivr
              </ExternalLink>
              . These hosts receive your IP address and the requested resource.
            </Entry>
            <Entry label="Contributions">
              <ExternalLink href="https://docs.github.com/en/site-policy/privacy-policies/github-general-privacy-statement">
                GitHub
              </ExternalLink>{" "}
              hosts the public repository and processes contributions, reviews
              and discussions.
            </Entry>
            <Entry label="Legal requests">
              We may disclose data to courts, regulators or public authorities
              when legally required or necessary to protect rights or safety.
            </Entry>
          </dl>
          <p>
            Providers may process data outside the European Economic Area. Their
            linked policies describe how they handle data and international
            transfers. See{" "}
            <ExternalLink href="https://www.cloudflare.com/trust-hub/gdpr/">
              Cloudflare’s transfer safeguards
            </ExternalLink>{" "}
            or email <PrivacyEmail /> for information about safeguards that
            apply to your data.
          </p>
        </Section>

        <Section id="purposes">
          <p>
            We rely on the following legal bases under{" "}
            <ExternalLink href="https://www.cnil.fr/fr/reglement-europeen-protection-donnees/chapitre2">
              Article 6 of the General Data Protection Regulation (GDPR)
            </ExternalLink>
            .
          </p>
          <dl className="divide-y">
            <Entry label="Providing the service">
              To provide the service you request, we authenticate players,
              maintain sessions, link accounts, import scores, calculate
              progress, handle guild membership and provide website, mod, API
              and bot features. This covers performing our contract with you or
              taking steps you request before entering it (Article 6(1)(b)).
            </Entry>
            <Entry label="Legitimate interests">
              We operate public competitions, display rankings and artwork,
              preserve map reviews and community contributions, moderate guilds,
              prevent abuse, protect accounts and diagnose failures. Our
              interests are in fair competition, service reliability, security,
              community safety and maintaining an open-source project (Article
              6(1)(f)).
            </Entry>
            <Entry label="Legal obligations and claims">
              We handle privacy requests and comply with binding legal demands
              (Article 6(1)(c)). We may also process information needed to
              establish or defend legal claims (Article 6(1)(f)).
            </Entry>
          </dl>
          <p>
            <strong>
              You can object to processing based on legitimate interests.
            </strong>{" "}
            We will consider your circumstances and stop that processing unless
            we have overriding compelling grounds or need the data for legal
            claims.
          </p>
        </Section>

        <Section id="security">
          <p>
            GuildSaber’s hosted service uses HTTPS, signed sessions, Secure and
            HttpOnly session cookies, access controls, checks on
            cookie-authenticated changes, rate limits and Cloudflare traffic
            protection. We restrict access to session records, credentials and
            infrastructure logs. No internet service can guarantee absolute
            security.
          </p>
        </Section>

        <Section id="rights">
          <p>
            Depending on the circumstances, you can ask for access, correction,
            erasure, restriction or a portable copy of your data. You can object
            to processing based on legitimate interests. Where we rely on
            consent, you can withdraw it at any time without affecting earlier
            lawful processing.
          </p>
          <p>
            Email <PrivacyEmail /> with enough information to find the record,
            such as your player ID or a link. Never send a password, cookie or
            sign-in ticket. We may ask for proportionate proof of identity. We
            respond without undue delay, normally within one month. If the
            number or complexity of requests requires up to two extra months, we
            will explain why within the first month.
          </p>
          <p>
            Read more about{" "}
            <ExternalLink href="https://www.cnil.fr/fr/reglement-europeen-protection-donnees/chapitre3">
              your GDPR rights
            </ExternalLink>
            . You can lodge a complaint with a data protection authority,
            including France’s{" "}
            <ExternalLink href="https://www.cnil.fr/fr/plaintes">
              Commission nationale de l’informatique et des libertés (CNIL)
            </ExternalLink>
            .
          </p>
        </Section>

        <Section id="children">
          <p>
            GuildSaber does not intentionally request sensitive information from
            children. If you are a parent or guardian with concerns about a
            child’s data, contact <PrivacyEmail /> so we can review the
            situation.
          </p>
        </Section>

        <Section id="changes">
          <p>
            We update this policy when our features, providers or legal
            obligations change. The date at the top identifies the current
            version. We will highlight material changes through the service or
            another appropriate channel.
          </p>
          <Button asChild variant="outline" className="min-h-11">
            <a href="#contents">
              <ArrowUp aria-hidden />
              Back to contents
            </a>
          </Button>
        </Section>
      </article>
    </main>
  )
}

export const Route = createFileRoute("/privacy-policy")({
  component: PrivacyPolicy,
})
