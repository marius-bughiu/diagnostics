# Forever CLR servicing instructions

These instructions cover Forever CLR work on the .NET diagnostics in this fork. Target `release/8.0` for .NET 8 servicing changes.

- Use the owning component issue to record applicability to .NET 8, the backport commit and test results. Document the reason when an advisory is inapplicable. Record the component commit and its regression test in the owning advisory issue.
- Use one regular release for each stable .NET 10 servicing release. Map `10.0.P` to Forever CLR `8.0.(1000 + 10 × P + R)` for P from 1 to 99 and R from 0 to 9. Start at revision 0. Increase R only for a correction to a published release. Keep the revision for CI retries. The central version policy defines SDK feature-band and package identities. [Version policy](https://github.com/marius-bughiu/dotnet#release-versions)
- Keep `Forever CLR` in human-readable text and `Forever.` in nuget.org IDs. Preserve assembly names, versions and public-key identities when re-identifying packages. Preserve upstream copyright, license and credits.
- Run a build or preview while reviewing fixes. Use the central release procedure only after all applicable advisories are resolved, the assembled artifacts contain the fixes, and the maintainer authorizes publication. [Release procedure](https://github.com/marius-bughiu/dotnet/blob/release/8.0.1xx/.github/fork-release/README.md)
