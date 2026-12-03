"""Exact candidate, disposable browser/Site/Sheet/Core/PostgreSQL acceptance.

All build and gameplay writes use ordinary authenticated owner APIs or controls.
Do not run against deployed services. A generated local signing key is used
only by the two fixture services; no synthetic earned receipts are installed.
"""
import base64
import os
import secrets
import uuid
from playwright.sync_api import expect, sync_playwright
import pillar2_acceptance as fixture

BASE, API, OUT = fixture.BASE, fixture.API, fixture.OUT
event, request = fixture.expect_event, fixture.request_on_page


def run_browser():
    os.environ["CharacterAuthority__MagicSigningKey"] = base64.b64encode(secrets.token_bytes(32)).decode()
    os.environ["CharacterAuthority__OpenSpellAccess"] = "false"
    os.environ["CharacterAuthority__SpellAcquisitionWindow"] = "current-earned-level"
    os.environ["CharacterAuthority__OrdinaryAdvancementBalancePolicy"] = "preserve-remaining"
    fixture.start_services()
    with sync_playwright() as p:
        executable = os.environ.get("PILLAR2_CHROMIUM_PATH")
        browser = p.chromium.launch(executable_path=executable, channel=None if executable else "chrome")
        _, page = fixture.login(browser, "owner")
        page.set_default_timeout(45000)
        errors = []
        page.on("pageerror", lambda error: errors.append(str(error)))
        catalog = request(page, "native-catalog", API + "/native-rules/ruleset")
        fingerprint = catalog["fingerprint"]

        def step(section):
            page.locator('[data-guided-builder-section="' + section + '"]').click()

        for fixture_id, class_name, expression in (
                ("direct", "Bard", "cooking"), ("mixed", "Bard", "painting"),
                ("red", "Bard", "singing"), ("human", "Warlock", None)):
            label = expression or "warlock"
            cid = fixture.UUIDS[fixture_id]
            api = API + "/characters/" + cid
            class_id = "class." + class_name.lower()
            request(page, label + "-bootstrap", api + "/sheet", "POST", {})
            page.goto(BASE + "/tools/character-sheet/characters/" + cid)
            page.locator('[data-character-sheet-state="rich-character"]').wait_for()
            page.locator('[data-sheet-mode-control="guided"]').click()
            step("class")
            page.locator('[data-builder-choice="startingClass"]').get_by_role("button", name="Choose", exact=True).click()
            page.locator('[data-rule-chooser="startingClass"]').get_by_role("button", name=class_name, exact=True).click()
            expect(page.get_by_role("button", name="Configure Class Choices", exact=True)).to_be_enabled()
            for ability in ("strength", "dexterity", "constitution", "intelligence", "wisdom", "charisma"):
                request(page, label + "-ability-" + ability, api + "/build/ability-scores/" + ability,
                        "PUT", {"score": 16 if ability == "charisma" else 14})
            step("species")
            page.get_by_role("button", name="Orc", exact=True).click()
            with page.expect_response(lambda r: r.request.method == "PUT" and "/origin/draft" in r.url) as pending:
                page.get_by_role("button", name="Select preset", exact=True).click()
            assert pending.value.ok
            page.get_by_role("button", name="Activate Native Origin", exact=True).click()
            expect(page.locator('[data-guided-builder-section="species"]')).to_have_attribute("data-guided-builder-status", "resolved")
            build = request(page, label + "-build", api + "/build")
            track = next(e for e in build["progressionEntries"] if e["ruleConceptKey"] == class_id)
            entry = track["id"]
            request(page, label + "-initial-hp", api + "/state/hit-point-gains/" + entry + "/1",
                    "PUT", {"hitDieValue": 8})
            # These choices establish actual source training while leaving
            # unrelated language/equipment materialization unfinalized.
            life = request(page, label + "-life-draft", api + "/life-experiences/draft")
            request(page, label + "-life-save", api + "/life-experiences/draft", "PUT", {
                "expectedRevision": life["revision"], "rulesetId": catalog["rulesetId"], "fingerprint": fingerprint,
                "proposal": {"upbringingId": "upbringing.giant-foundling", "backgroundId": "background.sage",
                             "selections": {}, "startingItemIds": {}}})
            for attempt in range(20):
                mechanics = request(page, label + "-training-preview-" + str(attempt), api + "/presentation")["mechanics"]
                choices = mechanics.get("ruleChoices", []) or []
                pending = [c for c in choices if c["kind"] in ("class-skill-proficiency", "skill-duplicate-replacement")
                           and c["state"] != "resolved"]
                if not pending:
                    break
                choice = pending[0]
                used = {c.get("selectedValue") for c in choices if c["groupKey"] == choice["groupKey"]}
                option = next(o for o in choice["options"] if o["value"] not in used)
                request(page, label + "-training-select-" + str(attempt), api + "/state/rules-inputs", "PUT",
                        {"kind": "choice", "key": choice["choiceKey"], "textValue": option["value"]})
            else:
                raise AssertionError("Unresolved starting training: " + label)
            page.reload()
            page.locator('[data-character-sheet-state="rich-character"]').wait_for()
            page.locator('[data-sheet-mode-control="guided"]').click()
            step("class")
            page.get_by_role("button", name="Configure Class Choices", exact=True).click()
            dialog = page.locator('[data-player-advancement="true"]')
            expect(dialog).to_be_visible()
            if expression:
                card = dialog.locator('[data-advancement-choice="native-decision.class.bard.expression"]')
                card.locator("select").select_option("artistic-expression.bard." + expression)
                card.get_by_role("button", name="Choose", exact=True).click()
            else:
                for key, value in (("patron", "patron.warlock.fiend"), ("pact", "pact.warlock.chain"),
                                   ("invocation.1", "invocation.eldritch-mind")):
                    card = dialog.locator('[data-advancement-choice="native-option.class.warlock.' + key + '"]')
                    card.locator("select").select_option(value)
                    card.get_by_role("button", name="Choose", exact=True).click()
            save = dialog.get_by_role("button", name="Save Class Choices", exact=True)
            expect(save).to_be_enabled(timeout=45000)
            with page.expect_response(lambda r: r.request.method == "POST" and r.url.endswith("/advancement/apply")) as saved:
                save.click()
            assert saved.value.ok, saved.value.text()
            dialog.get_by_role("button", name="Done", exact=True).click()
            page.reload()
            page.locator('[data-character-sheet-state="rich-character"]').wait_for()

            def verify_level(level):
                build = request(page, label + "-saved-level-" + str(level), api + "/build")
                event(label + "-level-" + str(level), next(e for e in build["progressionEntries"] if e["id"] == entry)["level"] == level)
                mechanics = request(page, label + "-projection-" + str(level), api + "/presentation")["mechanics"]
                event(label + "-class-resolved-" + str(level), mechanics["nativeClassConfiguration"]["status"] == "resolved",
                      mechanics["nativeClassConfiguration"])
                state = request(page, label + "-state-" + str(level), api + "/state")
                event(label + "-hit-dice-history-" + str(level), len(state["hitPointGains"]) == level)
                access = request(page, label + "-spell-access-" + str(level), api + "/state/magic/access")
                event(label + "-verified-access-" + str(level), access["status"] == "resolved", access.get("reason"))
                return access

            access = verify_level(1)
            # Acquire a genuine offered spell and verify the persisted decision.
            offered = next((o for o in access.get("opportunities", []) if o["operation"] == 0 and o["candidates"]
                            and (expression or o["category"] != 0)), None)
            assert offered is not None, (label, access)
            spell = offered["candidates"][0]["spellId"]
            request(page, label + "-acquire-first-spell", api + "/state/magic/acquisition", "POST",
                    {"eventId": "acceptance:" + str(uuid.uuid4()), "opportunityId": offered["id"], "occurrenceId": entry,
                     "spellId": spell, "expectedRevision": access["revision"]})
            page.reload()
            page.locator('[data-character-sheet-state="rich-character"]').wait_for()
            access = request(page, label + "-spell-reload", api + "/state/magic/access")
            event(label + "-spell-persisted", any(e["spellId"] == spell and e["acquisitionEventId"]
                  for e in access.get("entitlements", [])))
            if expression is None:
                event("warlock-fixed-eldritch-blast", any(
                    e["spellId"] == "spell.eldritch-blast" and e["paymentRoute"] == "at-will"
                    and e["acquisitionEventId"] is None for e in access.get("entitlements", [])))
                # Exercise the existing table-adjudicated independent resource
                # transition; this is not an automated cast or effect.
                request(page, "warlock-pact-current", api + "/state/rules-inputs", "PUT",
                        {"kind": "resource", "key": "resource.pact-magic", "integerValue": 1})
                spent = request(page, "warlock-pact-spend", api + "/state/resources/resolve", "POST",
                                {"resourceId": "resource.pact-magic", "spend": 1})
                event("warlock-pact-spent", spent["resolution"]["current"] == 0)
                recovered = request(page, "warlock-pact-recover", api + "/state/resources/resolve", "POST",
                                    {"resourceId": "resource.pact-magic", "rest": "short-rest"})
                event("warlock-pact-recovered", recovered["resolution"]["current"] == 1)
                event("warlock-independent-pact-payment-route", any(
                    e["spellId"] == spell and e["paymentRoute"] == "pact-magic"
                    for e in access.get("entitlements", [])), access.get("entitlements"))

            for level in range(2, 21):
                body = {"classAdvancementEntryId": entry, "expectedClassLevel": level - 1,
                        "hitDieValue": 5, "selectedOptions": {}}
                for attempt in range(40):
                    plan = request(page, f"{label}-preview-{level}-{attempt}", api + "/advancement/preview", "POST", body)
                    required = [c for c in plan["requiredChoices"] if c["state"] in ("required", "incomplete", "invalid")]
                    if not required and plan["canApply"]:
                        break
                    if not required:
                        raise AssertionError(plan)
                    choice = required[0]
                    used = {c.get("selectedValue") for c in plan["requiredChoices"] if c["choiceKey"] != choice["choiceKey"]}
                    candidates = [o for o in choice["options"] if o.get("eligibilityStatus") in (None, "eligible")
                                  and (choice["kind"] == "ability-score" or o["value"] not in used)]
                    assert candidates, (label, level, choice)
                    body["selectedOptions"][choice["choiceKey"]] = candidates[0]["value"]
                else:
                    raise AssertionError(plan)
                request(page, f"{label}-apply-{level}", api + "/advancement/apply", "POST", body)
                verify_level(level)
                if level in (2, 9, 20):
                    page.reload()
                    page.locator('[data-character-sheet-state="rich-character"]').wait_for()
                    page.screenshot(path=str(OUT / f"{label}-level-{level}.png"), full_page=True)
            event(label + "-twenty-earned-levels", True)
        event("no-browser-errors", not errors, errors)
        browser.close()


if __name__ == "__main__":
    fixture.run_browser = run_browser
    fixture.main()
