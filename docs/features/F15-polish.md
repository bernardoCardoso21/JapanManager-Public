# F15: Polish

**Model:** Sonnet 5.5 | **Depends on:** F14 | **Requirements:** 1 (portfolio), 5 (responsive)

## Goal

Comfortable on a phone, and ready to show as a portfolio piece.

## Scope

- Mobile and accessibility pass
- Root README with screenshots
- Privacy check before the repo becomes public

**Out of scope:** new features.

## Rules

**Mobile and accessibility:**

- Every page works at 375 px without horizontal page scrolling.
- Every form field has a label, every action works with the keyboard, and colour is never the only signal.

**README and screenshots:**

- The README covers what the app does, the architecture and why it's simple, how to run it and how to test it.
- Screenshots use only the fictional data from `seed/seed.sample.json`.

**Ask first:** whether to add Playwright for a few end-to-end tests (log in, complete a task, quick add an expense). It's a new package and needs browsers in CI.

## Tests

- Playwright happy paths, only if approved

## Tasks

- [x] Check every page at 375 px and fix problems
- [x] Check keyboard use, labels and contrast
- [x] Remove unused template code and styles
- [x] Write the README and take screenshots
- [x] Decide on Playwright with the user: not added, to keep the stack small
- [x] Complete the privacy check

## Acceptance criteria

- [x] Every page has been checked at 375 px and on desktop
- [x] Someone new can run the app with sample data by following the README
- [x] The public version contains no personal data in its files or history
