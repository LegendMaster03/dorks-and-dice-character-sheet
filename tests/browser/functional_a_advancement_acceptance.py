"""Workstream A advancement acceptance against isolated pinned Sheet/Core/Site services.
Only disposable owner records are mutated. No fixture declares readiness or grants.
"""
import os
from urllib.parse import urlencode
from playwright.sync_api import expect, sync_playwright
import pillar2_acceptance as fixture

BASE, API, OUT = fixture.BASE, fixture.API, fixture.OUT
event, request = fixture.expect_event, fixture.request_on_page


def run_browser():
    fixture.start_services()
    with sync_playwright() as p:
        executable = os.environ.get("PILLAR2_CHROMIUM_PATH")
        browser = p.chromium.launch(executable_path=executable,
                                    channel=None if executable else "chrome")
        _, page = fixture.login(browser, "owner")
        page.set_default_timeout(45000)
        errors = []
        page.on("pageerror", lambda error: errors.append(str(error)))
        ids = fixture.UUIDS

        def snapshot(name):
            page.screenshot(path=str(OUT / (name + ".png")), full_page=True)

        def step(section):
            page.locator('[data-guided-builder-section="' + section + '"]').click()

        def open_guided(name):
            page.goto(BASE + "/tools/character-sheet/characters/" + ids[name])
            page.locator('[data-character-sheet-state="rich-character"]').wait_for()
            page.locator('[data-sheet-mode-control="guided"]').click()
            expect(page.locator('[data-guided-builder]')).to_be_visible()

        def draft_url(name):
            return API + "/characters/" + ids[name] + "/origin/draft"

        def save_draft(name, action):
            with page.expect_response(lambda r: r.request.method == "PUT" and
                                      r.url.lower().endswith(draft_url(name).lower())) as pending:
                action()
            response = pending.value
            assert response.ok, response.text()
            result = response.json()
            assert result["activeGrants"] is False
            return result

        for name in ("direct", "red", "mixed"):
            request(page, "bootstrap-" + name, API + "/characters/" + ids[name] + "/sheet",
                    "POST", {}, 200)
        catalog = request(page, "native-catalog", API + "/native-rules/ruleset")
        fingerprint = catalog["fingerprint"]
        methods = request(page, "native-methods", API + "/native-rules/origins/methods?" +
                          urlencode({"fingerprint": fingerprint}))["methods"]

        open_guided("direct")
        class_nav = page.locator('[data-guided-builder-section="class"]')
        expect(class_nav).to_have_attribute("data-guided-builder-status", "incomplete")
        event("new-character-incomplete", True)
        step("class")
        page.locator('[data-builder-choice="startingClass"]').get_by_role("button", name="Choose", exact=True).click()
        page.locator('[data-rule-chooser="startingClass"]').get_by_role("button", name="Warlock", exact=True).click()
        configure = page.get_by_role("button", name="Configure Patron, Pact, and Invocations", exact=True)
        expect(configure).to_be_enabled()
        expect(page.get_by_text("Complete the mandatory class configuration.", exact=False)).to_be_visible()
        expect(class_nav).to_have_attribute("data-guided-builder-status", "incomplete")
        snapshot("functional-a-incomplete-warlock")

        step("abilities")
        strength = page.locator('[data-guided-builder-active-section="abilities"] [data-ability-key="strength"]')
        dexterity = page.locator('[data-guided-builder-active-section="abilities"] [data-ability-key="dexterity"]')
        strength.get_by_label("Strength Base Score").fill("10")
        dexterity.get_by_label("Dexterity Base Score").fill("14")
        strength.get_by_role("button", name="Set", exact=True).click()
        expect(strength.get_by_role("button", name="Replace", exact=True)).to_be_enabled()
        expect(dexterity.get_by_label("Dexterity Base Score")).to_have_value("14")
        expect(dexterity.get_by_text("Unsaved input", exact=True)).to_be_visible()
        step("background")
        step("abilities")
        expect(dexterity.get_by_label("Dexterity Base Score")).to_have_value("14")
        dexterity.get_by_role("button", name="Set", exact=True).click()
        expect(dexterity.get_by_role("button", name="Replace", exact=True)).to_be_enabled()
        event("unsaved-ability-retained-through-save-and-navigation", True)
        snapshot("functional-a-ability-drafts")
        # Fill remaining base inputs so unrelated missing ability scores do not
        # obscure the authoritative class configuration result.
        for key, name in (("constitution", "Constitution"), ("intelligence", "Intelligence"),
                          ("wisdom", "Wisdom"), ("charisma", "Charisma")):
            card = page.locator('[data-guided-builder-active-section="abilities"] [data-ability-key="' + key + '"]')
            card.get_by_label(name + " Base Score").fill("14")
            card.get_by_role("button", name="Set", exact=True).click()
            expect(card.get_by_role("button", name="Replace", exact=True)).to_be_enabled()

        step("species")
        page.get_by_role("button", name="Orc", exact=True).click()
        save_draft("direct", lambda: page.get_by_role("button", name="Select preset", exact=True).click())
        activate = page.get_by_role("button", name="Activate Native Origin", exact=True)
        expect(activate).to_be_visible()
        snapshot("functional-a-visible-conventional-activation")
        activate.click()
        expect(page.locator('[data-guided-builder-section="species"]')).to_have_attribute("data-guided-builder-status", "resolved")
        event("conventional-origin-activation", True)

        char_api = API + "/characters/" + ids["direct"]
        build = request(page, "read-level-one-build", char_api + "/build")
        entry = next(e for e in build["progressionEntries"] if e["ruleConceptKey"] == "class.warlock")
        request(page, "first-level-hit-die", char_api + "/state/hit-point-gains/" + entry["id"] + "/1",
                "PUT", {"hitDieValue": 8}, 200)
        step("class")
        with page.expect_response(lambda r: r.url.endswith("/advancement/preview") and r.request.method == "POST") as pending:
            configure.click()
        response = pending.value
        event("configure-preview-http", response.ok, {"status": response.status, "timing": response.headers.get("server-timing"), "body": response.text()[:1500]})

        dialog = page.locator('[data-player-advancement="true"]')
        prefix = "native-option.class.warlock."
        def choice(key):
            return dialog.locator('[data-advancement-choice="' + prefix + key + '"]')
        def select(key, value):
            card = choice(key)
            card.locator("select").select_option(value)
            card.get_by_role("button", name="Choose", exact=True).click()
            expect(card.locator("select")).to_have_value(value)
        select("patron", "patron.warlock.fiend")
        select("pact", "pact.warlock.chain")
        inv = choice("invocation.1")
        expect(inv.locator('option[value="invocation.devils-sight"]')).to_be_disabled()
        expect(inv.locator('option[value="invocation.eldritch-mind"]')).to_be_enabled()
        inv.get_by_text("Native option requirements", exact=True).click()
        expect(inv.get_by_text("Requires Warlock level 2; current level is 1.", exact=False).first).to_be_visible()
        snapshot("functional-a-level-one-eligibility")
        select("invocation.1", "invocation.eldritch-mind")
        expect(choice("patron").locator("select")).to_have_value("patron.warlock.fiend")
        expect(choice("pact").locator("select")).to_have_value("pact.warlock.chain")
        event("level-one-native-ineligible-and-eligible-options", True)
        save = dialog.get_by_role("button", name="Save Class Choices", exact=True)
        expect(save).to_be_enabled()
        save.click()
        dialog.get_by_role("button", name="Done", exact=True).click()
        expect(class_nav).to_have_attribute("data-guided-builder-status", "resolved")
        snapshot("functional-a-completed-class")
        # Exercise the remaining levels through the real authenticated Sheet
        # service in this browser session. Every choice comes from the proposal.
        page.reload()
        page.locator('[data-character-sheet-state="rich-character"]').wait_for()
        for level in range(2, 6):
            body = {"classAdvancementEntryId": entry["id"], "expectedClassLevel": level-1,
                    "hitDieValue": 5, "selectedOptions": {}}
            for attempt in range(12):
                plan = request(page, f"preview-level-{level}-{attempt}", char_api + "/advancement/preview", "POST", body, 200)
                event(f"target-level-{level}-{attempt}", plan["targetClassLevel"] == level)
                if plan["canApply"]:
                    break
                missing = [choice for choice in plan["requiredChoices"] if choice["state"] == "required"]
                assert missing, plan
                choice = missing[0]
                option = next(o for o in choice["options"] if o.get("eligibilityStatus") == "eligible")
                body["selectedOptions"][choice["choiceKey"]] = option["value"]
            assert plan["canApply"], plan
            asi_key = "native-asi." + entry["id"] + ":4"
            if level == 4:
                earned = next(c for c in plan["requiredChoices"] if c["choiceKey"] == asi_key)
                event("level-four-earned-asi-in-preview", earned["state"] == "incomplete" and
                      any(o["value"] == "constitution,constitution" for o in earned["options"]))
                allocated_body = {**body, "selectedOptions": {
                    **body["selectedOptions"], asi_key: "constitution,constitution"}}
                allocated = request(page, "preview-level-four-allocation", char_api + "/advancement/preview",
                                    "POST", allocated_body, 200)
                event("level-four-valid-asi-preview", allocated["canApply"] and
                      any(c["choiceKey"] == asi_key and c["state"] == "resolved"
                          for c in allocated["requiredChoices"]))
            request(page, f"apply-level-{level}", char_api + "/advancement/apply", "POST", body, 200)
            saved = request(page, f"read-level-{level}", char_api + "/build")
            event(f"persisted-level-{level}", next(e for e in saved["progressionEntries"] if e["id"] == entry["id"])["level"] == level)
            state = request(page, f"read-state-{level}", char_api + "/state")
            choices = {i["key"]: i.get("textValue") for i in state["rulesInputs"]}
            event(f"preserved-level-one-choices-{level}", all(choices.get(prefix+k) == v for k,v in [
                ("patron", "patron.warlock.fiend"), ("pact", "pact.warlock.chain"),
                ("invocation.1", "invocation.eldritch-mind")]))
            page.reload()
            page.locator('[data-character-sheet-state="rich-character"]').wait_for()
            if level in (4, 5):
                asi = page.locator('[data-rule-choice-key="' + asi_key + '"]')
                shortcut = page.locator('[data-sheet-mode-control="edit"]')
                expect(shortcut.locator('[data-editor-notification-count]')).to_be_visible(timeout=45000)
                expect(asi).to_have_count(0)
                shortcut.click()
                editor = page.locator('[data-character-editor-overlay="true"]')
                expect(editor).to_be_visible()
                editor.locator('[data-character-editor-navigation="abilities"]').click()
                expect(asi).to_be_visible(timeout=45000)
                expect(asi).to_have_attribute("data-rule-choice-state", "incomplete")
                provisional = request(page, f"pending-asi-level-{level}", char_api + "/presentation")["mechanics"]
                pending_con = next(a for a in provisional["abilityValues"] if a["key"] == "constitution")
                event(f"pending-asi-constitution-baseline-{level}", pending_con["effectiveValue"] == 14)
                if level == 5:
                    snapshot("functional-a-level-five-pending-ability-improvement")
                    asi.locator("select").select_option("constitution,constitution")
                    asi.get_by_role("button", name="Choose", exact=True).click()
                    expect(asi).to_have_attribute("data-rule-choice-state", "resolved", timeout=45000)
                    expect(asi.locator('[data-editor-choice-notification]')).to_have_count(0)
                    editor.get_by_role("button", name="Done", exact=True).click()
                    expect(asi).to_have_count(0)
                    page.reload()
                    page.locator('[data-character-sheet-state="rich-character"]').wait_for()
                    snapshot("functional-a-level-five-recovered-ability-improvement")
            if level == 5:
                presentation = request(page, f"effective-level-{level}", char_api + "/presentation")["mechanics"]
                con = next(a for a in presentation["abilityValues"] if a["key"] == "constitution")
                hp = next(h for h in presentation["healthTracks"] if h["role"] == "hit-points")
                event(f"effective-constitution-{level}", con["effectiveValue"] == 16)
                event(f"effective-maximum-hp-{level}", hp["maximum"] == 8 + 5 * (level - 1) + 3 * level)
                saved_state = request(page, f"saved-asi-{level}", char_api + "/state")
                event(f"persisted-level-four-allocation-{level}", any(
                    i["key"] == "native-asi." + entry["id"] + ":4" and
                    i.get("textValue") == "constitution,constitution" for i in saved_state["rulesInputs"]))
        snapshot("functional-a-level-five")
        event("no-page-errors", not errors, errors)
        browser.close()


if __name__ == "__main__":
    fixture.run_browser = run_browser
    fixture.main()
