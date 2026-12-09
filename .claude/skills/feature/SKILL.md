---
name: feature
description: Build or resume one JapanManager feature (F00-F15) from its doc in docs/features, from planning through tests and acceptance checks.
argument-hint: <feature number, e.g. F03>
disable-model-invocation: true
---

# Build feature $ARGUMENTS

Build exactly one feature. If no valid feature number was given, show the status table from `docs/README.md`, name the next feature whose dependencies are done, and stop.

## 1. Prepare

1. Read `docs/README.md` and the matching `docs/features/<number>-*.md`.
2. Read the rules in the feature doc. Its header cites section numbers of a requirements document that is not in this repository; ignore them.
3. Check the status table. If a dependency isn't `Done`, say which one and stop.
4. If the feature is `Done`, say so and stop.
5. Run `git status`. If there are uncommitted changes that don't belong to this feature, ask what to do with them.
6. If the session's model differs from the one in the table, say so once and let the user decide whether to switch.
7. If the feature is `In progress`, use the ticked tasks and the git log to find where to continue.

## 2. Plan

1. Look at how finished features solve the same problems, and follow their structure.
2. Enter plan mode and present a short plan: the files, the schema change, the order of work, and anything in the doc that is unclear or doesn't fit the code.
3. Ask open questions with `AskUserQuestion`, including everything under "Ask first" or "Check before coding" in the doc.
4. Wait for approval. Then set the status to `In progress` in `docs/README.md`.

## 3. Build

1. Follow the doc's task list in order and tick each task when it's finished.
2. Write the tests for business logic first, and see them fail for the right reason before implementing.
3. Make every schema change with the `db-migration` skill.
4. Stay within the doc's scope. Mention other ideas at the end instead of building them.
5. Ask before adding a package that `docs/README.md` doesn't list as approved.
6. If a rule turns out to be wrong or incomplete, ask the user, then update the feature doc so it matches what was built.

## 4. Verify

1. Run `dotnet build` and `dotnet test`. Both must pass with no new warnings.
2. Run the app and check each acceptance criterion in it. Use test data, not the user's real database.
3. Tick only the criteria that were actually checked. Leave the others open and say why.

## 5. Finish

1. Set the status to `Done` in `docs/README.md` only if every criterion is ticked. If some can only be checked by the user, leave it `In progress` and list them.
2. Don't commit or push unless the user asks.
3. Report:
   - what works now, and what wasn't verified
   - any decisions that differ from the doc
   - suggested commits, split into small steps
   - the next step: the review window if the table asks for one, otherwise the next feature and its model
