> **Note:** no CI checks (lint, tests, builds, security scans) run automatically on PRs
> from external contributors a maintainer will review the PR first and add the
> `ready-for-ci` label to trigger the pipeline. Please run the frontend/backend lint,
> typecheck and test commands locally before opening this PR. See
> [CONTRIBUTING.md](../CONTRIBUTING.md#-what-happens-after-you-open-a-pr) for details.
> Only the **DCO** check (it reads the commit messages and runs no code of your PR) starts on
> its own: every commit needs a `Signed-off-by` line.

## Description
<!-- Provide a general summary of your changes and why we should accept them. -->

## Related Issue
<!-- Enter the issue number this PR addresses or closes (e.g., "Closes #123"). -->
Closes #

## Type of Change
<!-- Check all that apply. -->
- [ ] Bug fix (non-breaking change which fixes an issue)
- [ ] New feature (non-breaking change which adds functionality)
- [ ] Breaking change (fix or feature that would cause existing functionality to change)
- [ ] Documentation update (no code changes)
- [ ] Refactor (no functional or API changes)

## How Has This Been Tested?
<!-- Please describe in detail how you tested your changes. -->
<!-- Include details of your test environment, and the tests you ran. -->
- [ ] Test A
- [ ] Test B

## Checklist
<!-- Go over all the following points, and put an "x" in all the boxes that apply. -->
- [ ] All my commits are signed off (`git commit -s`), see [DCO](../CONTRIBUTING.md#-sign-your-commits-dco)
- [ ] My code follows the style guidelines of this project
- [ ] I have performed a self-review of my code
- [ ] I have commented my code, particularly in hard-to-understand areas
- [ ] I have made corresponding changes to the documentation
- [ ] My changes generate no new warnings
- [ ] I have added tests that prove my fix is effective or that my feature works
- [ ] New and existing unit tests pass locally with my changes
- [ ] Any dependent changes have been merged and published