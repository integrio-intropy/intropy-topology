# 0018 — A topic has one owning system

## Status

Accepted (2026-12-28). Builds on [0014](0014-one-pubsub-per-system.md) and
[0017](0017-registry-messages-carry-their-schema-pin.md).

## Context

Registry messages let one system subscribe to another system's message. The model does not say
which of the two owns the topic. Take product consolidation, which publishes
`product-updated`, and product catalog, which subscribes to it. Their graph records contain:

| | product-consolidation | product-catalog |
|---|---|---|
| `topics[].pubsub` | `product-consolidation-pubsub` | `product-catalog-pubsub` |
| `topics[].topic` | `products` | `products` |
| `messagegroups[].name` | `product-consolidation` | `product-catalog` |

On the broker this is one topic. In the records it is two:

- **The pubsub differs by design.** Under 0014 each system has its own pubsub component, all
  pointing at the environment's shared broker. `(pubsub, topic)` therefore identifies a topic
  within a system, not within an environment.
- **The message group claims ownership.** `MessageGroupResource` is documented as the ownership
  boundary for message identities and is named after the system. The catalog's record therefore
  claims a message the catalog does not own.

A reader that joins the records can guess that the topics are the same from the name, but
cannot tell the owner's record from a user's. It also cannot tell a subscriber whose publisher
is elsewhere from one that listens on a topic nobody publishes to. 0017 leaves a related
question open: how a subscriber learns a topic its publisher's system overrides.

## Decision

- **A topic is owned by the system that publishes to it.** A topic the system only subscribes
  to is external when every message on it is a registry message.
- **Ownership is derived, not declared.** `Build()` computes it from edges and pins the model
  already has. There is still no `AddTopic`: a topic remains a derivation of its messages.

  | In this system | Topic is |
  |---|---|
  | Has a publisher | owned |
  | Only subscribers, all messages pinned | external |
  | Only subscribers, any message unpinned | owned, and the unpublished-topic warning stands |

  The external case is the one 0017 already exempts from that warning.
- **`TopicResource` and the graph record's topic carry the result**, as `Ownership` and
  `"ownership": "external"`. The graph omits it for an owned topic, so the records of systems
  without external topics are unchanged. It is not named `kind: external`, which on a port
  means "reached without a Dapr binding".
- **The subscriber does not name the owner.** The owner is a fact of another system, and a copy
  here would drift (0010). Tooling that holds every system's record resolves it.
- **Within an environment, a topic is identified by its name**, as 0014 already implies for
  systems on the shared broker. Tooling with all the records can then check:

  | Finding | Meaning |
  |---|---|
  | External topic, no owner | The publisher is not deployed, or uses another topic |
  | Topic with two owners | A name collision, or a topic that several systems publish to |

## Alternatives considered

- **Declare topics explicitly**, with separate calls for owned and external topics. The
  difference is visible in the code, but the topic becomes a second declaration that can
  contradict the message, and in the common case it repeats what the edges say.
- **Store the owner or topic in the registry.** Every subscriber could look it up. It would put
  transport facts beside the contract, and the registry would have to follow deployment changes.
- **Name the owner in the subscriber's declaration.** The record would stand alone, but it
  repeats another system's fact, and renaming the publisher would break its subscribers.

## Consequences

- Ownership says who is responsible for a topic's name and contents. It does not say who creates
  it: this library provisions no topics.
- A subscription, with its unhandled-message choice, still belongs to the subscribing system.
- A wrong topic override becomes detectable once the records are joined. The subscriber still
  has to be told the topic, so 0017's question is only partly answered.
- The local host can tell which topics have no local publisher. It could offer to publish sample
  events to them; that is a separate change.

## Not covered

- **Commands and shared topics.** When several systems send to one receiver, the receiver should
  own the topic, but this rule makes every sender an owner. The same happens when several systems
  publish different messages to one topic. An explicit override on the message would cover both;
  there is none until a concrete case needs it.
- **Message groups.** An external message is still listed under the subscribing system's group.
  The registry's message group would be right, but the declaration carries only the schema group.
  Until that changes, `Ownership` on the topic is what tells a reader the message is another
  system's.
- **The environment checks.** They belong to tooling that holds every system's record. An external
  topic without an owner should warn rather than block a deployment: a block would force
  publishers to be deployed before their subscribers.
