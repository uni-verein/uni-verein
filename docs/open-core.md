# Open core

Uni-verein is **open core** software. This repository is the core: everything a club needs to run
its own installation. It is licensed under [Apache-2.0](../LICENSE).

For managed operation (one hosted service for many clubs) a **private extension** exists or will
exist. It is a separate, closed code base that uses this core. This repository does not contain it,
does not reference it, and does not change its behaviour because of it.

## What stays in the core

Every feature that a self-hosted club needs stays open. That includes backup and restore, two-factor
authentication, SEPA, the income and expense statement export, e-mail, the calendar and the receipt
management. A feature does not move into the private extension because it is useful.

The private extension only covers what a single club never needs:

- managing many clubs on one platform (creating, suspending and deleting them)
- billing and plans
- platform-wide administration and operation
- storage and key-management adapters for the hosted service

## Rules for the core

1. The core never refers to the private extension, not by name, not by reflection and not by naming
   convention.
2. The core defines **contracts** (interfaces, option classes, events). The private extension replaces
   implementations through dependency injection. The core has no `if (isCloud)` branches. Behaviour
   that differs between installations is switched with the edition and its capabilities.
3. The contracts are an API surface: they follow SemVer, and every change is listed in the
   [`CHANGELOG.md`](../CHANGELOG.md). Contract tests in the core can be reused against other
   implementations.
4. "Tenant" is a neutral concept in the core. "Managed" only exists as an edition value and cannot be
   enabled by configuration alone.

The contribution rules that follow from this are in the Open-core section of
[`CONTRIBUTING.md`](../CONTRIBUTING.md#-open-core).

## License

Apache-2.0 allows anyone to use the core in a hosted service, including a proprietary one. The name
and logo "uni-verein" are not part of that license, see [`TRADEMARK.md`](../TRADEMARK.md).

## Contributions

Contributions are accepted under the same license with a
[Developer Certificate of Origin](https://developercertificate.org/) sign-off (`git commit -s`), not
with a contributor license agreement. Contributors keep their copyright. The core is not relicensed
without the agreement of all contributors, because there is no CLA that would allow it. The
details are in [`CONTRIBUTING.md`](../CONTRIBUTING.md#-sign-your-commits-dco).
