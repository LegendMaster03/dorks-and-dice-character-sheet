"""Workstream E acceptance against isolated pinned Sheet/Core/Site services.
Only disposable owner records are mutated. No fixture declares readiness or grants.
"""
import os
from urllib.parse import urlencode
from playwright.sync_api import expect, sync_playwright
import pillar2_acceptance as fixture

BASE, API, OUT = fixture.BASE, fixture.API, fixture.OUT
event, request = fixture.expect_event, fixture.request_on_page


def run_browser():
    spells_ui = os.environ.get("SPELLS_UI") == "1"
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

        for name in ("direct", "red", "mixed", "drow"):
            request(page, "bootstrap-" + name, API + "/characters/" + ids[name] + "/sheet",
                    "POST", {}, 200)
        catalog = request(page, "native-catalog", API + "/native-rules/ruleset")
        fingerprint = catalog["fingerprint"]
        methods = request(page, "native-methods", API + "/native-rules/origins/methods?" +
                          urlencode({"fingerprint": fingerprint}))["methods"]

        # Fresh disposable character: reproduce the Infernal initialization path
        # through the actual owner UI, native Core, and PostgreSQL ledger.
        open_guided("drow")
        step("class")
        page.locator('[data-builder-choice="startingClass"]').get_by_role("button", name="Choose", exact=True).click()
        page.locator('[data-rule-chooser="startingClass"]').get_by_role("button", name="Warlock", exact=True).click()
        step("species")
        page.get_by_label("Search Species and Ancestries").fill("Infernal Tiefling")
        page.get_by_role("button", name="Infernal Tiefling", exact=True).click()
        save_draft("drow", lambda: page.get_by_role("button", name="Select preset", exact=True).click())
        size = page.get_by_role("checkbox", name="Medium", exact=True)
        expect(size).to_be_enabled()
        save_draft("drow", size.click)
        ability = page.get_by_role("checkbox", name="Charisma", exact=True)
        expect(ability).to_be_enabled()
        save_draft("drow", ability.click)
        page.get_by_role("button", name="Activate Native Origin").click()
        page.get_by_text("Origin construction is committed at revision 1", exact=False).wait_for()
        infernal_api = API + "/characters/" + ids["drow"]
        ledger_url = infernal_api + "/state/innate-spells"
        # Use the normal advancement application service, not direct store
        # mutations or assumed eligibility, to reach the limited-use levels.
        for key in ("strength", "dexterity", "constitution", "intelligence", "wisdom", "charisma"):
            request(page, "infernal-base-" + key, infernal_api + "/build/ability-scores/" + key,
                    "PUT", {"score": 14}, 200)
        build = request(page, "infernal-build", infernal_api + "/build")
        class_entry = next(x for x in build["progressionEntries"] if x["ruleConceptKey"] == "class.warlock")
        entry_id = class_entry["id"]
        prefix = "native-option.class.warlock."
        choices = {prefix + "patron": "patron.warlock.fiend",
                   prefix + "pact": "pact.warlock.chain",
                   prefix + "invocation.1": "invocation.eldritch-mind"}
        configure = {"classAdvancementEntryId": entry_id, "classConceptKey": "class.warlock",
                     "configureCurrentLevel": True, "expectedClassLevel": 1, "selectedOptions": choices}
        # Earn the starting level through the same public training and Hit Die
        # contracts used by native_class_acceptance.py. Do not bypass receipts.
        request(page, "infernal-initial-hp", infernal_api + "/state/hit-point-gains/" + entry_id + "/1",
                "PUT", {"hitDieValue": 8})
        life = request(page, "infernal-life-draft", infernal_api + "/life-experiences/draft")
        request(page, "infernal-life-save", infernal_api + "/life-experiences/draft", "PUT", {
            "expectedRevision": life["revision"], "rulesetId": catalog["rulesetId"], "fingerprint": fingerprint,
            "proposal": {"upbringingId": "upbringing.giant-foundling", "backgroundId": "background.sage",
                         "selections": {}, "startingItemIds": {}}})
        for attempt in range(20):
            mechanics = request(page, "infernal-training-preview-" + str(attempt), infernal_api + "/presentation")["mechanics"]
            training = mechanics.get("ruleChoices", []) or []
            pending = [c for c in training if c["kind"] in ("class-skill-proficiency", "skill-duplicate-replacement",
                                                            "class-equipment-proficiency", "equipment-duplicate-replacement")
                       and c["state"] != "resolved"]
            if not pending:
                break
            choice = pending[0]
            used = {c.get("selectedValue") for c in training if c["groupKey"] == choice["groupKey"]}
            eligible = [o for o in choice["options"] if o["value"] not in used]
            assert eligible, choice
            request(page, "infernal-training-select-" + str(attempt), infernal_api + "/state/rules-inputs", "PUT",
                    {"kind": "choice", "key": choice["choiceKey"], "textValue": eligible[0]["value"]})
        else:
            raise AssertionError("Unresolved Infernal starting training")
        plan = request(page, "infernal-configure-preview", infernal_api + "/advancement/preview", "POST", configure)
        assert plan["canApply"], plan
        request(page, "infernal-configure-apply", infernal_api + "/advancement/apply", "POST", configure)
        assert request(page, "infernal-before-initialize", ledger_url)["ledger"] is None
        applied = request(page, "infernal-initialize", ledger_url, "POST",
                          {"action": "initialize", "grantId": None, "expectedRevision": None})
        assert applied["status"] == "Applied" and applied["revision"] == 0, applied
        initialized = request(page, "infernal-initialized", ledger_url)
        assert initialized["ledger"]["characterLevel"] == 1, initialized
        assert initialized["ledger"]["remainingFreeCasts"] == {}, initialized
        page.reload()
        assert request(page, "infernal-reload", ledger_url)["ledger"] == initialized["ledger"]
        event("infernal-initialization-and-persistence", True)

        def check_spell_course(level):
            view = request(page, "infernal-entitlements-" + str(level), infernal_api + "/presentation")["mechanics"]
            spells = [x for x in view.get("spellcastingProfiles", []) if x["key"].startswith("innate.")]
            for spell, unlock in (("fire bolt", 1), ("thaumaturgy", 1), ("hellish rebuke", 3), ("darkness", 5)):
                profile = next(x for x in spells if spell in x["label"].lower())
                assert profile["castingAbility"].lower() == "charisma", profile
                availability = next(x["value"] for x in profile["metadata"] if x["key"] == "availability")
                assert availability == ("Available" if level >= unlock else "Unlocks at character level " + str(unlock)), profile

        check_spell_course(1)
        request(page, "infernal-pact-balance", infernal_api + "/state/rules-inputs", "PUT",
                {"kind": "resource", "key": "resource.pact-magic", "integerValue": 1})
        spent_grant = None
        def read_ledger(label):
            return request(page, label, ledger_url)["ledger"]

        for level in range(2, 6):
            advance = {"classAdvancementEntryId": entry_id, "classConceptKey": "class.warlock",
                       "expectedClassLevel": level - 1, "hitDieValue": 4, "selectedOptions": choices}
            for attempt in range(12):
                plan = request(page, f"infernal-l{level}-preview-{attempt}",
                               infernal_api + "/advancement/preview", "POST", advance)
                missing = next((x for x in plan["requiredChoices"]
                                if x["kind"] == "invocation" and not x.get("selectedValue")
                                and x["choiceKey"] not in choices), None)
                if plan["canApply"]:
                    break
                assert missing is not None, plan
                eligible = next((x for x in missing["options"] if x.get("eligibilityStatus") == "eligible"
                                 and x["value"] not in choices.values()), None)
                assert eligible is not None, missing
                choices[missing["choiceKey"]] = eligible["value"]
            assert plan["canApply"], plan
            applied = request(page, f"infernal-l{level}-apply", infernal_api + "/advancement/apply", "POST", advance)
            assert applied["plan"]["targetClassLevel"] == level, applied
            check_spell_course(level)
            # Exercise the actual usage panel for synchronization, expenditure,
            # recovery, and its depleted button. Reload from owner state first.
            page.reload()
            page.locator('[data-character-sheet-state="rich-character"]').wait_for()
            guided_close = page.locator('[data-sheet-mode-control="guided-close"]')
            if guided_close.is_visible():
                guided_close.click()
            page.locator('[data-sheet-section-tab="spells"]').click()
            usage = page.locator('[data-innate-ledger="true"]')
            spell_usage = page.locator('[data-sheet-section="spells"] [data-innate-usage-key]')
            expect(usage).to_be_visible(timeout=45000)
            if spells_ui:
                expect(page.locator('[data-sheet-section="spells"] [data-innate-ledger="true"]')).to_be_visible()
                expect(page.locator('[data-spell-group="0"] [data-innate-spell-key]').first).to_be_visible()
                expect(page.locator('[data-spell-group="1"] [data-innate-spell-key]').first).to_be_visible()
                expect(page.locator('[data-spell-group="2"] [data-innate-spell-key]').first).to_be_visible()
                expect(page.locator('[data-spell-group="innate"]')).to_have_count(0)
            usage.get_by_role("button", name="Innate usage", exact=True).click()
            usage.get_by_role("button", name="Load innate usage", exact=True).click()
            usage.get_by_role("button", name="Synchronize level advancement", exact=True).click()
            expect(usage.get_by_text("Saved free-cast balances at character level " + str(level), exact=False)).to_be_visible()
            ledger = read_ledger(f"infernal-l{level}-synced")
            assert ledger["characterLevel"] == level, ledger
            pools = ledger["remainingFreeCasts"]
            page.keyboard.press("Escape")
            if level == 3:
                assert list(pools.values()) == [1], pools
                spent_grant = next(iter(pools))
                spell_usage.get_by_role("button", name="Record free cast", exact=False).click()
                expect(spell_usage.locator('[data-remaining-free-casts="0"]')).to_be_visible()
                expect(spell_usage.get_by_role("button", name="Record free cast", exact=False)).to_be_disabled()
                spent = read_ledger("infernal-l3-spent")
                assert spent["remainingFreeCasts"][spent_grant] == 0
                rejected = request(page, "infernal-exhausted-use", ledger_url, "POST",
                                   {"action": "spend", "grantId": spent_grant,
                                    "expectedRevision": spent["revision"]}, 422)
                assert rejected["reason"] == "insufficient-free-casts", rejected
                assert read_ledger("infernal-l3-rejected-state") == spent
                usage.get_by_role("button", name="Innate usage", exact=True).click()
                usage.get_by_role("button", name="Record innate Short Rest", exact=True).click()
                expect(spell_usage.locator('[data-remaining-free-casts="0"]')).to_be_visible()
                page.keyboard.press("Escape")
                assert read_ledger("infernal-l3-rested")["remainingFreeCasts"][spent_grant] == 0
            elif level == 5:
                assert len(pools) == 2 and pools[spent_grant] == 0, pools
                assert list(v for k, v in pools.items() if k != spent_grant) == [1], pools
                enabled = spell_usage.locator("button[data-remaining-free-casts]:not([disabled])")
                expect(enabled).to_have_count(1)
                enabled.click()
                expect(spell_usage.locator('[data-remaining-free-casts="0"]')).to_have_count(2)
                assert set(read_ledger("infernal-l5-depleted")["remainingFreeCasts"].values()) == {0}
                usage.get_by_role("button", name="Innate usage", exact=True).click()
                usage.get_by_role("button", name="Record innate Long Rest", exact=True).click()
                expect(spell_usage.locator('[data-remaining-free-casts="1"]')).to_have_count(2)
                page.keyboard.press("Escape")
                recovered = read_ledger("infernal-l5-recovered")
                assert set(recovered["remainingFreeCasts"].values()) == {1}
                state = request(page, "infernal-pact-independent", infernal_api + "/state")
                assert any(x["key"] == "resource.pact-magic" and x["integerValue"] == 1
                           for x in state["rulesInputs"]), state
                page.reload()
                assert read_ledger("infernal-l5-reloaded") == recovered
        event("infernal-warlock-levels-1-3-5-ordinary-advancement-and-usage-ui", True)

        open_guided("direct")
        class_nav = page.locator('[data-guided-builder-section="class"]')
        expect(class_nav).to_have_attribute("data-guided-builder-status", "incomplete")
        event("new-character-incomplete", True)
        step("class")
        page.locator('[data-builder-choice="startingClass"]').get_by_role("button", name="Choose", exact=True).click()
        page.locator('[data-rule-chooser="startingClass"]').get_by_role("button", name="Warlock", exact=True).click()
        configure = page.get_by_role("button", name="Configure Class Choices", exact=True)
        expect(configure).to_be_enabled()
        expect(page.get_by_text("Complete the mandatory class configuration.", exact=False)).to_be_visible()
        expect(class_nav).to_have_attribute("data-guided-builder-status", "incomplete")
        snapshot("functional-e-incomplete-warlock")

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
        snapshot("functional-e-ability-drafts")
        # Fill remaining base inputs so unrelated missing ability scores do not
        # obscure the authoritative class configuration result.
        for key, name in (("constitution", "Constitution"), ("intelligence", "Intelligence"),
                          ("wisdom", "Wisdom"), ("charisma", "Charisma")):
            card = page.locator('[data-guided-builder-active-section="abilities"] [data-ability-key="' + key + '"]')
            card.get_by_label(name + " Base Score").fill("14")
            card.get_by_role("button", name="Set", exact=True).click()
            expect(card.get_by_role("button", name="Replace", exact=True)).to_be_enabled(timeout=45000)

        step("class")
        page.locator('[data-sheet-mode-control="guided-close"]').click()
        edit_toggle = page.locator('[data-sheet-mode-control="edit"]')
        expect(edit_toggle.locator('[data-editor-notification-count="5"]')).to_be_visible(timeout=45000)
        edit_toggle.click()
        class_editor = page.locator('[data-character-editor-overlay="true"]')
        expect(class_editor.locator('[data-editor-class-requirement]')).to_have_count(3)
        expect(class_editor.locator('[data-character-editor-navigation="class"] [data-editor-notification-count="3"]')).to_be_visible()
        class_editor.locator('[data-editor-configure-class]').click()
        dialog = page.locator('[data-player-advancement="true"]')
        expect(dialog).to_be_visible()
        assert not dialog.evaluate("(element) => !!element.closest('[inert]')")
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
        snapshot("functional-e-level-one-eligibility")
        select("invocation.1", "invocation.eldritch-mind")
        expect(choice("patron").locator("select")).to_have_value("patron.warlock.fiend")
        expect(choice("pact").locator("select")).to_have_value("pact.warlock.chain")
        event("level-one-native-ineligible-and-eligible-options", True)
        save = dialog.get_by_role("button", name="Save Class Choices", exact=True)
        expect(save).to_be_enabled()
        save.click()
        dialog.get_by_role("button", name="Done", exact=True).click()
        expect(class_editor.locator('[data-editor-class-requirement]')).to_have_count(0, timeout=45000)
        class_editor.get_by_role("button", name="Done", exact=True).click()
        # Pending configuration is discoverable without interrupting the gameplay sheet.
        shortcut = page.locator('[data-sheet-mode-control="edit"]')
        expect(shortcut.locator('[data-editor-notification-count="2"]')).to_be_visible(timeout=45000)
        expect(page.locator('[data-rule-choice-key^="native-class-skill."]')).to_have_count(0)
        shortcut.click()
        editor = page.locator('[data-character-editor-overlay="true"]')
        expect(editor).to_be_visible()
        expect(editor.locator('[data-character-editor-section]')).to_have_count(1)
        expect(page.locator(".dd-sheet__top-row")).to_have_count(1)
        assert page.locator(".dd-sheet__top-row").evaluate("(element) => !!element.closest('[inert]')")
        skill_nav = editor.locator('[data-character-editor-navigation="skills"]')
        expect(skill_nav.locator('[data-editor-notification-count="2"]')).to_be_visible()
        skill_nav.click()
        # Authored starting-class Skill slots are actual native choices.
        # Choose distinct skills that will not overlap the later Life Experiences.
        for index, value in enumerate(("skill.religion", "skill.investigation")):
            card = page.locator('[data-rule-choice-key^="native-class-skill."]').nth(index)
            expect(card).to_be_visible()
            card.locator("select").select_option(value)
            card.get_by_role("button", name="Choose", exact=True).click()
            expect(card).to_have_attribute("data-rule-choice-state", "resolved", timeout=45000)
            expect(editor.locator('[data-character-editor-section="skills"]')).to_be_visible()
            if index == 0:
                expect(skill_nav.locator('[data-editor-notification-count="1"]')).to_be_visible()
        expect(skill_nav.locator('[data-editor-notification-count]')).to_have_count(0)
        snapshot("functional-e-completed-class")
        editor.get_by_role("button", name="Done", exact=True).click()
        expect(shortcut.locator('[data-editor-notification-count]')).to_have_count(0)
        expect(page.locator('[data-rule-choice-key^="native-class-skill."]')).to_have_count(0)
        page.locator('[data-sheet-mode-control="guided"]').click()
        expect(class_nav).to_have_attribute("data-guided-builder-status", "resolved", timeout=45000)
        step("review")
        expect(page.locator("[data-establishment-review]")).to_have_attribute("data-establishment-review", "not-recorded")
        expect(page.get_by_text("Saved choices and independently applied Origins remain usable.", exact=False)).to_be_visible()
        page.reload()
        page.locator('[data-character-sheet-state="rich-character"]').wait_for()
        page.locator('[data-sheet-mode-control="guided"]').click()
        expect(page.locator('[data-guided-builder-active-section="review"]')).to_be_visible()
        expect(class_nav).to_have_attribute("data-guided-builder-status", "resolved")
        event("reload-resume-and-saved-class-readiness", True)
        snapshot("functional-e-review-no-authority")

        step("species")
        page.get_by_role("button", name="Orc", exact=True).click()
        save_draft("direct", lambda: page.get_by_role("button", name="Select preset", exact=True).click())
        activate = page.get_by_role("button", name="Activate Native Origin", exact=True)
        expect(activate).to_be_visible()
        snapshot("functional-e-visible-conventional-activation")
        activate.click()
        expect(page.locator('[data-guided-builder-section="species"]')).to_have_attribute("data-guided-builder-status", "resolved")
        event("conventional-origin-activation", True)

        # The absence of a whole-character receipt must not prevent a
        # resolved ordinary check. Exercise the actual sheet controls.
        page.locator('[data-sheet-mode-control="guided-close"]').click()
        expect(page.locator('.dd-sheet-header [data-advancement-entry-point]')).to_have_count(0)
        edit_toggle.click()
        class_editor.locator('[data-character-editor-navigation="class"]').click()
        advance = class_editor.locator('[data-advancement-entry-point="edit-character"]')
        expect(advance).to_be_visible(timeout=45000)
        expect(page.locator('.dd-advancement-shell__actions')).to_have_count(0)
        expect(page.locator('.dd-advancement-overview')).to_have_count(0)
        advance.click()
        workspace = page.locator('[data-player-advancement="true"]')
        expect(workspace.locator('.dd-advancement-overview')).to_be_visible()
        expect(class_editor).to_have_attribute("inert", "")
        workspace.get_by_role("button", name="Close", exact=True).click()
        expect(workspace).to_have_count(0)
        expect(advance).to_be_focused()
        class_editor.get_by_role("button", name="Done", exact=True).click()
        expect(class_editor).to_have_count(0)
        # Top-level training details form one group across both lanes.
        shared_cards = os.environ.get("SHARED_FLOATING_CARDS") == "1"
        if shared_cards:
            page.set_viewport_size({"width": 1800, "height": 1000})
        skill = page.locator('.dd-sheet__skills details[name="dd-training-detail"]').first
        competency = page.locator('.dd-sheet__competencies details[name="dd-training-detail"]').first
        competencies_tab = page.get_by_role("tab", name="Competencies", exact=True)
        expect(page.get_by_role("tab", name="Training", exact=True)).to_have_attribute("aria-selected", "true")
        competencies_tab.click()
        skill.locator("summary").first.click()
        expect(skill).to_have_attribute("open", "")
        if shared_cards:
            expect(skill.locator(":scope > .dd-floating-card")).to_have_attribute("popover", "auto")
            expect(skill.locator(":scope > .dd-floating-card:popover-open")).to_be_visible()
            page.set_viewport_size({"width": 420, "height": 900})
            expect(skill).to_have_attribute("open", "")
            expect(skill.locator(":scope > .dd-floating-card")).not_to_have_attribute("popover", "auto")
            page.set_viewport_size({"width": 1800, "height": 1000})
            expect(skill.locator(":scope > .dd-floating-card:popover-open")).to_be_visible()
            event("shared-training-layout-transitions-while-open", True)
        competency.locator("summary").first.focus()
        page.keyboard.press("Enter")
        expect(competency).to_have_attribute("open", "")
        expect(skill).not_to_have_attribute("open", "")
        if shared_cards:
            expect(competency.locator(":scope > .dd-floating-card:popover-open")).to_be_visible()
            expect(skill.locator(":scope > .dd-floating-card:popover-open")).to_have_count(0)
        assert competency.locator(".dd-competency-disclosure__body").evaluate(
            """el => { const r = el.getBoundingClientRect();
                const x = r.left + Math.min(8, r.width / 2);
                const y = r.top + Math.min(8, r.height / 2);
                return el.contains(document.elementFromPoint(x, y)); }""")
        page.keyboard.press("Escape")
        expect(competency).not_to_have_attribute("open", "")
        skill.locator("summary").first.click()
        expect(skill).to_have_attribute("open", "")
        page.locator('.dd-sheet-header__name').click()
        expect(skill).not_to_have_attribute("open", "")
        event("compact-advancement-and-exclusive-training-disclosures", True)
        # The V3 combat band is measured on the rendered sheet, not the viewport
        # alone. Verify desktop density, preserved hit areas and narrow reflow.
        original_viewport = page.viewport_size
        page.set_viewport_size({"width": 1800, "height": 1000})
        band = page.locator(".dd-combat-band")
        expect(band).to_be_visible()
        desktop = band.evaluate("""el => {
            const rect = node => {
                const r = node.getBoundingClientRect();
                return { x: r.x, y: r.y, width: r.width, height: r.height, right: r.right };
            };
            const shield = el.querySelector('.dd-ac-shield');
            return { band: rect(el), cards: Array.from(el.children, rect),
                shield: rect(shield), rem: parseFloat(getComputedStyle(document.documentElement).fontSize),
                segments: shield.querySelectorAll('[data-ac-segment]').length,
                controls: shield.querySelectorAll('.dd-ac-shield__control').length };
        }""")
        assert len(desktop["cards"]) == 4, desktop
        for card in desktop["cards"]:
            assert card["x"] >= desktop["band"]["x"] - 1 and card["right"] <= desktop["band"]["right"] + 1, desktop
        for index, a in enumerate(desktop["cards"]):
            for b in desktop["cards"][index + 1:]:
                assert (a["right"] <= b["x"] + 1 or b["right"] <= a["x"] + 1
                        or a["y"] + a["height"] <= b["y"] + 1 or b["y"] + b["height"] <= a["y"] + 1), desktop
        assert desktop["shield"]["width"] <= 7.5 * desktop["rem"] + 1, desktop
        assert desktop["segments"] == desktop["controls"] == 5, desktop
        snapshot("functional-e-compact-combat-desktop")
        page.set_viewport_size({"width": 420, "height": 900})
        narrow = band.evaluate("""el => {
            const r = el.getBoundingClientRect();
            const cards = Array.from(el.children, c => c.getBoundingClientRect());
            return { width: r.width, left: r.left, right: r.right,
                cards: cards.map(c => ({ x: c.x, y: c.y, right: c.right })),
                rem: parseFloat(getComputedStyle(document.documentElement).fontSize) };
        }""")
        assert narrow["width"] < 28 * narrow["rem"], narrow
        assert max(c["y"] for c in narrow["cards"]) > min(c["y"] for c in narrow["cards"]), narrow
        assert all(c["x"] >= narrow["left"] - 1 and c["right"] <= narrow["right"] + 1 for c in narrow["cards"]), narrow
        # In the narrow stack, the next Tab after the last Skill leads to
        # Training, and Shift+Tab returns to the same Skill, not to Actions.
        training_tab = page.get_by_role("tab", name="Training", exact=True)
        training_tab.click()
        training_tab.press("Shift+Tab")
        previous = page.locator(":focus")
        assert previous.evaluate("(element) => !!element.closest('.dd-sheet__skills')")
        page.keyboard.press("Tab")
        expect(training_tab).to_be_focused()
        assert training_tab.evaluate("""element => {
            const top = selector => document.querySelector(selector).getBoundingClientRect().top;
            return top('.dd-combat-band') < top('.dd-sheet__main')
                && top('.dd-sheet__main') < top('.dd-sheet__skills')
                && top('.dd-sheet__skills') < element.getBoundingClientRect().top;
        }""")
        competencies_tab.click()
        snapshot("functional-e-compact-combat-narrow")
        if original_viewport is not None:
            page.set_viewport_size(original_viewport)
        event("compact-combat-band-v3-responsive", True)
        if shared_cards:
            page.set_viewport_size({"width": 420, "height": 900})
            skill.locator("summary").first.click()
            expect(skill).to_have_attribute("open", "")
            expect(skill.locator(":scope > .dd-floating-card")).not_to_have_attribute("popover", "auto")
            skill.locator("summary").first.click()
            expect(skill).not_to_have_attribute("open", "")
            page.set_viewport_size({"width": 1440, "height": 900})
            event("shared-wide-training-card-narrow-inline-disclosure", True)
        expect(page.locator('[data-ordinary-checks="true"]')).to_have_count(0)
        panel = page.locator(".dd-contextual-check-popover")
        result = panel.locator('[data-ordinary-check-result="true"]')
        # Persistent Competency levels must not become generic roll controls.
        expect(page.locator('.dd-sheet__competencies .dd-competency-row__state').first).to_be_visible()
        expect(page.locator('.dd-sheet__competencies [data-contextual-roll]')).to_have_count(0)
        expect(page.locator('[data-contextual-roll^="training:competency."]')).to_have_count(0)
        event("competency-levels-not-generic-roll-targets", True)
        def open_roll(key):
            if panel.is_visible():
                page.keyboard.press("Escape")
                expect(panel).not_to_be_visible()
            page.locator('[data-contextual-roll="' + key + '"]').first.click(timeout=45000)
            expect(panel).to_be_visible(timeout=45000)
            if shared_cards:
                expect(panel).to_have_attribute("data-floating-card", "true")
            expect(panel.locator('[data-contextual-check="' + key + '"]')).to_be_visible()

        def roll_mode(mode):
            panel.locator('[data-check-roll-mode="' + mode + '"]').click()

        for key, label in (("ability:strength", "Strength Check"),
                           ("save:save.dexterity", "Dexterity Save"),
                           ("initiative", "Initiative"),
                           ("training:skill.religion", "Religion")):
            open_roll(key)
            expect(panel.get_by_label("Fear source in line of sight")).to_have_count(0)
            roll_mode("automatic")
            expect(result).to_contain_text(label + ":")
            expect(result).to_contain_text(" = ")
        roll_mode("advantage")
        expect(result).to_contain_text("Advantage [")
        roll_mode("disadvantage")
        expect(result).to_contain_text("Disadvantage [")
        event("ordinary-resolved-checks-without-establishment-receipt", True)
        snapshot("functional-e-ordinary-checks")
        page.keyboard.press("Escape")
        expect(panel).not_to_be_visible()

        # Use a persisted native condition, then reload before rolling.
        conditions_url = API + "/characters/" + ids["direct"] + "/state/conditions"
        request(page, "poisoned-condition", conditions_url, "POST",
                {"conceptKey": "condition.poisoned"}, 200)
        page.reload()
        page.locator('[data-character-sheet-state="rich-character"]').wait_for()
        open_roll("ability:strength")
        roll_mode("automatic")
        expect(result).to_contain_text("Disadvantage [", timeout=45000)
        event("ordinary-check-native-condition-mode", True)
        snapshot("functional-e-condition-check")

        # Declared Emphasis is available independently of condition mode.
        expect(panel.locator('[data-check-roll-mode="take-10"]')).to_have_count(0)
        expect(panel.locator('[data-check-roll-mode="take-20"]')).to_have_count(0)
        roll_mode("emphasis")
        expect(result).to_contain_text("Emphasis [")
        expect(result).to_contain_text("player-declared roll mode")
        event("declared-emphasis-check", True)

        # The player-facing manual editor must not be mounted on mobile
        # or desktop; defense totals still come from the native mechanics.
        original_viewport = page.viewport_size
        for width in (390, 1440):
            page.set_viewport_size({"width": width, "height": 900})
            expect(page.locator("[data-character-sheet-shell]")).to_be_visible()
            expect(page.locator("[data-manual-defense-contributions]")).to_have_count(0)
            expect(page.get_by_text("Defense Contributions", exact=True)).to_have_count(0)
            combat = page.get_by_role("region", name="Combat summary")
            expect(combat.locator("[data-armor-class-location='combat'] .dd-ac-shield")).to_have_count(1)
            expect(combat.get_by_text("AC Details", exact=True)).to_have_count(0)
            ac_control = combat.locator(".dd-ac-shield__control").first
            ac_control.click()
            expect(combat.get_by_role("group", name="Armor Class breakdown")).to_be_visible()
            page.keyboard.press("Escape")
            expect(combat.get_by_role("group", name="Armor Class breakdown")).not_to_be_visible()
            expect(combat.get_by_role("heading", name="Conditions", exact=True)).to_have_count(1)
            defense = combat.locator(".dd-combat-band__defenses")
            for title in ("Defenses", "Resistances", "Immunities", "Vulnerabilities",
                          "Damage Reduction", "Spell Resistance"):
                expect(defense.get_by_text(title, exact=True)).to_have_count(1)
        if original_viewport is not None:
            page.set_viewport_size(original_viewport)
        event("manual-defense-editor-absent-at-both-breakpoints", True)

        # Verify native defense contribution and resource persistence through
        # the actual authenticated character service, not mocked projections.
        char_api = API + "/characters/" + ids["direct"]
        def presentation(label):
            return request(page, label, char_api + "/presentation")["mechanics"]

        def armor(label):
            return {v["key"]: v["effectiveValue"] for v in presentation(label)["defenses"]["values"]}

        before = armor("medium-unarmored")
        assert before == {"ac.base": 10, "ac.normal": 12, "ac.touch": 12,
                          "ac.flat-footed": 10, "ac.touch-flat-footed": 10}, before
        # Ordinary armor and shields are actual inventory occurrences, not
        # manually supplied AC contribution facts. Use the established owner
        # inventory contract, preserving the exact defense-profile assertions.
        armor_inventory = char_api + "/state/inventory"

        def add_defense_item(key):
            state = request(page, "defense-add-" + key, armor_inventory, "POST", {"conceptKey": key})
            return next(item["id"] for item in state["inventoryItemOccurrences"] if item["ruleConceptKey"] == key)

        def equip_defense_item(item_id, label, manufactured_size=False, usable_shield=None):
            body = {"quantity": 1, "isCarried": True, "isEquipped": True,
                    "isAttuned": False, "containerOccurrenceId": None}
            if manufactured_size:
                body["armorManufacturedSizeIndex"] = 0
            if usable_shield is not None:
                body["shieldUsableOrdinaryUnmodified"] = usable_shield
            request(page, label, armor_inventory + "/" + item_id, "PUT", body)

        leather = add_defense_item("baseitem.leather-armor")
        equip_defense_item(leather, "equip-leather", manufactured_size=True)
        # Intrinsic Base AC is independent of ordinary worn equipment contributions.
        after = armor("ordinary-armor-projection")
        assert after == {"ac.base": 10, "ac.normal": 14, "ac.touch": 12,
                         "ac.flat-footed": 12, "ac.touch-flat-footed": 10}, after
        buckler = add_defense_item("baseitem.buckler")
        equip_defense_item(buckler, "equip-buckler")
        # Equipping alone is not a declaration of ordinary usable shield state.
        assert armor("undeclared-shield-projection") == {
            "ac.base": 10, "ac.touch": 12, "ac.touch-flat-footed": 10}
        equip_defense_item(buckler, "declare-usable-ordinary-buckler", usable_shield=True)
        shielded = armor("ordinary-armor-and-shield-projection")
        assert shielded == {"ac.base": 10, "ac.normal": 15, "ac.touch": 12,
                            "ac.flat-footed": 13, "ac.touch-flat-footed": 10}, shielded
        assert all(not x["label"].endswith(" (baseline)") for x in presentation("ordinary-defense-labels")["defenses"]["values"])
        request(page, "remove-shield", armor_inventory + "/" + buckler, "DELETE")
        assert armor("shield-removed") == after
        request(page, "remove-armor", armor_inventory + "/" + leather, "DELETE")
        assert armor("armor-removed") == before
        event("native-unarmored-and-inventory-defense", True)

        request(page, "cooking-task-ability", char_api + "/state/rules-inputs", "PUT",
                {"kind": "choice", "key": "native-competency-ability.competency.cooking",
                 "textValue": "intelligence"}, 200)
        mechanics = presentation("declared-cooking-projection")
        cooking = next(x for x in mechanics["competencies"]["entries"] if x["key"] == "competency.cooking")
        assert cooking["effectiveValue"] == 0, cooking
        assert cooking["activityCheckModifier"] == 2, cooking
        assert cooking["activityCheckAbility"] == "intelligence", cooking
        # A transient task read uses a different ability without changing
        # persistent level, ordinary Skill defaults, or the saved declaration.
        before_task = request(page, "before-transient-task", char_api + "/state")
        transient = request(page, "transient-cooking", char_api + "/presentation?" +
            urlencode({"taskTrainingKey": "competency.cooking", "taskAbility": "strength"}))["mechanics"]
        cooking = next(x for x in transient["competencies"]["entries"] if x["key"] == "competency.cooking")
        assert cooking["effectiveValue"] == 0 and cooking["activityCheckModifier"] == 0, cooking
        assert cooking["activityCheckAbility"] == "strength", cooking
        after_task = request(page, "after-transient-task", char_api + "/state")
        assert before_task["rulesInputs"] == after_task["rulesInputs"], after_task
        ordinary = presentation("ordinary-cooking-after-task")
        cooking = next(x for x in ordinary["competencies"]["entries"] if x["key"] == "competency.cooking")
        assert cooking["activityCheckAbility"] == "intelligence" and cooking["activityCheckModifier"] == 2, cooking
        event("competency-task-ability-native-calculation", True)
        retired_before = request(page, "before-retired-training-write", char_api + "/state")
        request(page, "reject-retired-skill-rank", char_api + "/state/rules-inputs", "PUT",
                {"kind": "competencyRank", "key": "skill.hide", "integerValue": 1}, 400)
        request(page, "reject-retired-competency-proficiency", char_api + "/state/rules-inputs", "PUT",
                {"kind": "training", "key": "competency.cooking", "booleanValue": True}, 400)
        retired_after = request(page, "after-retired-training-write", char_api + "/state")
        assert retired_before["rulesInputs"] == retired_after["rulesInputs"], retired_after
        event("retired-training-writes-do-not-mutate-state", True)

        if os.environ.get("COMPETENCY_LEVEL_PROGRESSION") == "1":
            assert cooking["levelName"] == "Untrained", cooking
            assert cooking["maximumLevel"] == 6 and cooking["maximumAllocatedRanks"] == 6, cooking
            assert "ranks" not in cooking and "earnedRanks" not in cooking, cooking
            ranks_url = char_api + "/state/rules-inputs"
            ranks_body = {"kind": "competencyRank", "key": "competency.cooking", "integerValue": 7}
            before_ranks = request(page, "competency-before-invalid-rank", char_api + "/state")
            request(page, "competency-reject-over-cap", ranks_url, "PUT", ranks_body, 400)
            after_ranks = request(page, "competency-after-invalid-rank", char_api + "/state")
            assert before_ranks["rulesInputs"] == after_ranks["rulesInputs"], after_ranks
            ranks_body["integerValue"] = 6
            request(page, "competency-allocate-at-cap", ranks_url, "PUT", ranks_body, 200)
            capped = next(x for x in presentation("competency-at-cap")["competencies"]["entries"]
                          if x["key"] == "competency.cooking")
            assert capped["effectiveValue"] == 6 and capped["levelName"] == "Grandmaster", capped
            assert capped["allocatedRanks"] == 6 and capped["maximumAllocatedRanks"] == 6, capped
            assert capped["activityCheckModifier"] == 8, capped
            page.reload()
            page.locator('[data-character-sheet-state="rich-character"]').wait_for()
            competencies_tab.click()
            disclosure = page.locator('[data-competency-disclosure="competency.cooking"]')
            expect(disclosure.locator(".dd-competency-row__state")).to_have_text("Grandmaster")
            expect(disclosure.locator(".dd-competency-row__state button")).to_have_count(0)
            expect(disclosure.locator("[data-contextual-roll]")).to_have_count(0)
            if disclosure.get_attribute("open") is None:
                disclosure.locator("summary").first.click()
            level_fact = disclosure.locator(".dd-competency-fact").filter(
                has=page.get_by_text("Level", exact=True))
            expect(level_fact.locator("dd")).to_have_text("Grandmaster · 6 / 6")
            expect(disclosure.locator(".dd-training-use-description__text")).to_contain_text("Prepare food and meals")
            expect(disclosure.locator('input[type="number"]')).to_have_count(0)
            snapshot("functional-e-competency-level-and-cap")
            page.locator('[data-sheet-mode-control="edit"]').click()
            editor = page.locator('[data-character-editor-overlay="true"]')
            expect(editor).to_be_visible()
            editor.locator('[data-character-editor-navigation="competencies"]').click()
            adjustment = editor.locator('[data-competency-level-adjustment="competency.cooking"]')
            adjustment.locator("summary").click()
            expect(adjustment.locator('input[type="number"]')).to_have_attribute("max", "6")
            expect(adjustment.locator('input[type="number"]')).to_have_value("6")
            snapshot("functional-e-competency-editor-level-and-cap")
            adjustment.locator('input[type="number"]').focus()
            page.keyboard.press("Escape")
            expect(editor).to_have_count(0)
            expect(page.locator('[data-sheet-mode-control="edit"]')).to_be_focused()
            request(page, "competency-clear-allocation", ranks_url + "/competencyRank?" +
                    urlencode({"key": "competency.cooking"}), "DELETE", expected=200)
            cleared = next(x for x in presentation("competency-cleared")["competencies"]["entries"]
                           if x["key"] == "competency.cooking")
            assert cleared["effectiveValue"] == 0 and cleared["levelName"] == "Untrained", cleared
            event("core-owned-competency-level-and-allocation-limit", True)

        request(page, "initialize-pact-magic", char_api + "/state/rules-inputs", "PUT",
                {"kind": "resource", "key": "resource.pact-magic", "integerValue": 1}, 200)
        for rest in ("short-rest", "long-rest"):
            request(page, "spend-pact-" + rest, char_api + "/state/resources/resolve", "POST",
                    {"resourceId": "resource.pact-magic", "spend": 1}, 200)
            page.reload()
            page.locator('[data-character-sheet-state="rich-character"]').wait_for()
            state = request(page, "zero-pact-" + rest, char_api + "/state")
            assert any(x["key"] == "resource.pact-magic" and x["integerValue"] == 0
                       for x in state["rulesInputs"]), state
            request(page, "recover-pact-" + rest, char_api + "/state/resources/resolve", "POST",
                    {"resourceId": "resource.pact-magic", "rest": rest}, 200)
            state = request(page, "recovered-pact-" + rest, char_api + "/state")
            assert any(x["key"] == "resource.pact-magic" and x["integerValue"] == 1
                       for x in state["rulesInputs"]), state
        event("pact-zero-reload-short-and-long-recovery", True)
        if spells_ui:
            page.reload()
            page.locator('[data-sheet-section-tab="spells"]').click(timeout=45000)
            spell_panel = page.locator('[data-sheet-section="spells"]')
            pact = spell_panel.locator('[data-spellcasting-resource-key="resource.pact-magic"]')
            expect(pact).to_be_visible()
            pact.get_by_role("button", name="Manage Pact Magic", exact=True).click()
            expect(pact.locator(".dd-floating-card:popover-open")).to_be_visible()
            page.keyboard.press("Escape")
            expect(pact.locator(".dd-floating-card:popover-open")).to_have_count(0)
            # The old manual spell editor is retired. Real acquisition is
            # exposed only through independently authorized earned opportunities.
            expect(spell_panel.get_by_role("button", name="Manage Spells", exact=True)).to_have_count(0)
            expect(spell_panel.get_by_role("button", name="Verified spell access", exact=True)).to_be_visible()
            request(page, "reject-manual-spell", char_api + "/state/rules-inputs", "PUT",
                    {"kind": "knownSpell", "key": "spell.magic-missile"}, 400)
            state = request(page, "after-rejected-manual-spell", char_api + "/state")
            assert not any(x["kind"] == "knownSpell" for x in state["rulesInputs"]), state
            event("retired-manual-spell-write-and-verified-access-control", True)

        # Owner state is valid input for independently supported native
        # statistics even when a table is adjudicating item/condition effects.
        inventory_url = char_api + "/state/inventory"
        def primary(label):
            view = presentation(label)
            return {
                "abilityValues": view["abilityValues"],
                "savingThrows": view["savingThrows"],
                "combatFundamentals": view["combatFundamentals"],
                "movement": view.get("movement"),
                "healthTracks": view.get("healthTracks"),
                "training": {entry["key"]: entry["effectiveValue"]
                             for entry in view["competencies"]["entries"]},
                "defenses": {entry["key"]: entry["effectiveValue"]
                             for entry in view["defenses"]["values"]},
            }
        expected_primary = primary("before-manual-state")
        state = request(page, "manual-item-add", inventory_url, "POST",
                        {"customName": "QA manual item", "quantity": 1}, 200)
        item = next(x for x in state["inventoryItemOccurrences"] if x.get("customName") == "QA manual item")
        # A saved occurrence is visible on the compact Inventory tab, while
        # currency and item mutation forms are disclosed only on request.
        page.reload()
        page.locator('[data-sheet-section-tab="inventory"]').click(timeout=45000)
        inventory = page.locator("[data-inventory-character]")
        expect(inventory).to_be_visible(timeout=45000)
        row = inventory.locator('[data-inventory-occurrence-id="' + item["id"] + '"]')
        expect(row).to_be_visible()
        expect(inventory.locator("[data-custom-inventory-form]")).to_have_count(0)
        item_card = row.locator("[data-inventory-popover]")
        expect(item_card).not_to_be_visible()
        row.locator(".dd-inventory-row__name").click()
        expect(item_card).to_be_visible()
        if shared_cards:
            expect(item_card).to_have_attribute("data-floating-card", "true")
        page.keyboard.press("Escape")
        expect(item_card).not_to_be_visible()
        inventory.locator('[popovertarget="inventory-currency"]').first.click()
        expect(inventory.locator('[data-inventory-popover="inventory-currency"]')).to_be_visible()
        page.keyboard.press("Escape")
        expect(inventory.locator('[data-inventory-popover="inventory-currency"]')).not_to_be_visible()
        search = inventory.locator("[data-inventory-search]")
        if shared_cards:
            row.locator(".dd-inventory-row__name").click()
            expect(item_card).to_be_visible()
            # Change search without a pointer click that would light-dismiss.
            search.evaluate("""el => { el.value = 'does-not-match-the-qa-item';
                el.dispatchEvent(new Event('input')); }""")
            expect(item_card).not_to_be_visible()
            expect(row).not_to_be_visible()
            event("shared-inventory-filter-dismisses-hidden-card", True)
        search.fill("does-not-match-the-qa-item")
        expect(row).not_to_be_visible()
        search.fill("QA manual item")
        expect(row).to_be_visible()
        inventory.locator("[data-inventory-manage]").click()
        expect(inventory.locator("[data-custom-inventory-form]")).to_have_count(1)
        inventory.locator("[data-inventory-manage]").click()
        expect(inventory.locator("[data-custom-inventory-form]")).to_have_count(0)
        search.fill("")
        snapshot("functional-e-compact-inventory")
        for equipped, attuned in ((False, False), (True, False), (True, True), (False, True), (False, False)):
            label = str(int(equipped)) + str(int(attuned))
            request(page, "manual-item-" + label, inventory_url + "/" + item["id"], "PUT",
                    {"quantity": 1, "isCarried": True, "isEquipped": equipped,
                     "isAttuned": attuned, "containerOccurrenceId": None}, 200)
            actual = primary("manual-item-projection-" + label)
            # An unclassified equipped item might be armor or a shield. Core
            # withholds dependent AC and walking speed, not independent stats.
            expected = dict(expected_primary)
            if equipped:
                expected["defenses"] = {"ac.base": expected_primary["defenses"]["ac.base"]}
                expected["movement"] = None
                # Pinned Core's AffectedArmorSkillIds plus the authored
                # composite ancestors (Acrobatics, Athletics, Stealth).
                # Other Skills and all Competencies retain their values.
                affected = {
                    "skill.balance", "skill.climb", "skill.jump", "skill.swim",
                    "skill.tumble", "skill.escape-artist", "skill.move-silently",
                    "skill.perform-dance", "skill.acrobatics", "skill.athletics",
                    "skill.stealth",
                }
                assert affected <= expected_primary["training"].keys()
                expected["training"] = {
                    key: "—" if key in affected else value
                    for key, value in expected_primary["training"].items()
                }
            assert actual == expected, {key: {"actual": actual.get(key), "expected": expected.get(key)}
                                        for key in expected if actual.get(key) != expected.get(key)}
        request(page, "manual-item-remove", inventory_url + "/" + item["id"], "DELETE")
        assert primary("manual-item-removed-projection") == expected_primary
        if os.environ.get("INVENTORY_PROJECTION") == "1":
            # This disposable direct-character fixture has no awarded inventory.
            state = request(page, "native-inventory-baseline", char_api + "/state")
            assert not state["inventoryItemOccurrences"], state["inventoryItemOccurrences"]
            page.reload()
            page.locator('[data-sheet-section-tab="inventory"]').click(timeout=45000)
            expect(inventory.locator(".dd-inventory-overview__weight")).to_have_text("0 lb")
            in_place = os.environ.get("EQUIPMENT_IN_PLACE") == "1"
            if in_place:
                # Seed the ordinary item through the existing authenticated owner
                # API. This regression drives equip/unequip, not catalog search.
                state = request(page, "seed-native-equipment-fixture", inventory_url, "POST",
                                {"conceptKey": "baseitem.longsword"}, 200)
                page.reload()
                page.locator('[data-sheet-section-tab="inventory"]').click(timeout=45000)
            else:
                inventory.locator("[data-inventory-manage]").click()
                candidate = inventory.locator(".dd-rule-chooser__result").filter(has_text="baseitem.longsword")
                candidate.get_by_role("button", name="Add", exact=True).click()
                expect(inventory.locator(".dd-inventory-overview__weight")).to_have_text("3 lb")
                state = request(page, "native-inventory-acquired", char_api + "/state")
                inventory.locator("[data-inventory-manage]").click()
            sword = next(x for x in state["inventoryItemOccurrences"] if x["ruleConceptKey"] == "baseitem.longsword")
            expect(inventory.locator(".dd-inventory-overview__weight")).to_have_text("3 lb")
            sword_row = inventory.locator('[data-inventory-occurrence-id="' + sword["id"] + '"]')
            expect(sword_row).to_contain_text("Longsword")
            expect(sword_row).to_contain_text("3 lb")
            equip = sword_row.locator(".dd-inventory-equip-toggle")
            if in_place:
                search = page.get_by_role("searchbox", name="Search inventory")
                search.fill("Longsword")
                page.locator('[data-inventory-filter-option="equipment"]').click()
                page.evaluate("""() => {
                    const shell = document.querySelector('[data-character-sheet-shell]');
                    window.equipView = {
                        shell,
                        header: shell.querySelector('.dd-sheet-header'),
                        nav: shell.querySelector('.dd-sheet__main .dd-primary-nav'),
                        scroll: shell.querySelector('[data-sheet-scroll="inventory"]')
                    };
                }""")
                equip.focus()
                equip.press("Space")
                page.locator("[data-equipment-update]").wait_for(state="detached")
                expect(equip).to_be_focused()
                expect(search).to_have_value("Longsword")
                expect(page.locator('[data-inventory-filter-option="equipment"]')).to_have_attribute("aria-pressed", "true")
                assert page.evaluate("""() => {
                    const old = window.equipView;
                    const shell = document.querySelector('[data-character-sheet-shell]');
                    return old.shell === shell && old.header === shell.querySelector('.dd-sheet-header')
                        && old.nav === shell.querySelector('.dd-sheet__main .dd-primary-nav')
                        && old.scroll === shell.querySelector('[data-sheet-scroll="inventory"]');
                }""")
            else:
                equip.check()
            expect(equip).to_be_checked()
            expect(inventory.locator(".dd-inventory-overview__weight")).to_have_text("3 lb")
            state = request(page, "native-inventory-equipped", char_api + "/state")
            assert next(x for x in state["inventoryItemOccurrences"] if x["id"] == sword["id"])["isEquipped"]
            if os.environ.get("ACTION_PROJECTION") == "1":
                view = presentation("native-actions-equipped")
                assert view["actionProjectionStatus"] == "partial", view
                weapon_key = "weapon:" + sword["id"].lower()
                blade = next(a for a in view["actions"] if a["key"] == weapon_key)
                assert blade["actionStatus"] == "partial" and blade.get("attackOrCheck") is None
                assert blade.get("damage") is None
                blast_key = "feature:class-feature.warlock.eldritch-blast"
                assert any(a["key"] == blast_key for a in view["actions"])
                page.locator('[data-sheet-section-tab="actions"]').click()
                actions_panel = page.locator('[data-sheet-section="actions"]')
                expect(actions_panel.locator('[data-action-state="partial"]')).to_be_visible()
                weapon = actions_panel.locator('[data-action-row-key="' + weapon_key + '"]')
                blast = actions_panel.locator('[data-action-row-key="' + blast_key + '"]')
                expect(weapon).to_be_visible()
                expect(blast).to_be_visible()
                expect(weapon.locator('[data-action-roll]')).to_have_count(0)
                actions_panel.locator('[data-action-filter="attack"]').click()
                expect(weapon).to_be_visible()
                expect(blast).to_be_visible()
                weapon.locator(".dd-action-name__button").click()
                card = weapon.locator(".dd-action-detail")
                expect(card).to_be_visible()
                expect(card).to_contain_text("Effective weapon attack")
                if shared_cards:
                    expect(card).to_have_attribute("data-floating-card", "true")
                    page.set_viewport_size({"width": 420, "height": 900})
                    expect(card).to_be_visible()
                    bounds = card.bounding_box()
                    assert bounds is not None and bounds["x"] >= 0 and bounds["x"] + bounds["width"] <= 421, bounds
                    page.set_viewport_size({"width": 1440, "height": 900})
                    event("shared-card-resizes-while-open", True)
                page.keyboard.press("Escape")
                expect(card).not_to_be_visible()
                weapon.locator(".dd-action-name__button").click()
                expect(card).to_be_visible()
                actions_panel.locator('[data-action-filter="all"]').click()
                expect(card).not_to_be_visible()
                blast.locator(".dd-action-name__button").click()
                blast_card = blast.locator(".dd-action-detail")
                expect(blast_card).to_be_visible()
                expect(card).not_to_be_visible()
                page.keyboard.press("Escape")
                expect(blast_card).not_to_be_visible()
                snapshot("functional-e-native-action-candidates")
                page.set_viewport_size({"width": 420, "height": 900})
                expect(weapon).to_be_visible()
                weapon.locator(".dd-action-name__button").click()
                expect(card).to_be_visible()
                bounds = card.bounding_box()
                assert bounds is not None and bounds["x"] >= 0 and bounds["x"] + bounds["width"] <= 421, bounds
                snapshot("functional-e-native-action-mobile-detail")
                page.keyboard.press("Escape")
                page.set_viewport_size({"width": 1440, "height": 900})
                page.locator('[data-sheet-section-tab="inventory"]').click()
                event("native-action-candidates-filter-and-popover", True)
            if in_place:
                equip.focus()
                equip.press("Space")
                page.locator("[data-equipment-update]").wait_for(state="detached")
                expect(equip).to_be_focused()
                expect(search).to_have_value("Longsword")
                assert page.evaluate("""() => window.equipView.scroll ===
                    document.querySelector('[data-sheet-scroll="inventory"]')""")
                event("equip-and-unequip-preserve-mounted-sheet", True)
            else:
                equip.uncheck()
            expect(equip).not_to_be_checked()
            if os.environ.get("ACTION_PROJECTION") == "1":
                page.locator('[data-sheet-section-tab="actions"]').click()
                expect(page.locator('[data-action-row-key="' + weapon_key + '"]')).to_have_count(0)
                page.locator('[data-sheet-section-tab="inventory"]').click()
                event("native-action-candidate-removes-on-unequip", True)
            sword_row.locator(".dd-inventory-row__name").click()
            card = sword_row.locator("[data-inventory-popover]")
            expect(card).to_be_visible()
            card.get_by_label("Quantity", exact=True).fill("2")
            card.get_by_role("button", name="Save item state").click()
            expect(inventory.locator(".dd-inventory-overview__weight")).to_have_text("6 lb")
            expect(sword_row.locator(".dd-inventory-equip-toggle")).to_be_disabled()
            if shared_cards:
                expect(card).to_be_visible()
                expect(sword_row.locator(".dd-inventory-row__name")).to_have_attribute("aria-expanded", "true")
                page.keyboard.press("Escape")
                expect(card).not_to_be_visible()
                expect(sword_row.locator(".dd-inventory-row__name")).to_be_focused()
                event("shared-inventory-card-restores-source-after-save", True)
            page.keyboard.press("Escape")
            page.reload()
            page.locator('[data-sheet-section-tab="inventory"]').click(timeout=45000)
            expect(inventory.locator(".dd-inventory-overview__weight")).to_have_text("6 lb")
            snapshot("functional-e-native-inventory")
            request(page, "native-inventory-remove", inventory_url + "/" + sword["id"], "DELETE")
            assert primary("native-inventory-removed") == expected_primary
            event("native-inventory-acquisition-equip-quantity-reload", True)
        state = request(page, "manual-condition-add", conditions_url, "POST",
                        {"customName": "QA table reminder"}, 200)
        condition = next(x for x in state["conditions"] if x.get("customName") == "QA table reminder")
        assert primary("manual-condition-projection") == expected_primary
        page.reload()
        page.locator('[data-character-sheet-state="rich-character"]').wait_for()
        open_roll("ability:strength")
        roll_mode("automatic")
        expect(result).to_contain_text("player-declared roll mode", timeout=45000)
        roll_mode("normal")
        expect(result).to_contain_text("Strength Check: d20")
        request(page, "manual-condition-remove", conditions_url + "/" + condition["id"], "DELETE")
        assert primary("manual-condition-removed-projection") == expected_primary
        state = request(page, "native-condition-state", char_api + "/state")
        poisoned = next(x for x in state["conditions"] if x.get("ruleConceptKey") == "condition.poisoned")
        request(page, "native-condition-remove", conditions_url + "/" + poisoned["id"], "DELETE")
        assert primary("native-condition-removed-projection") == expected_primary

        # A linked condition whose native definition is unpublished must
        # retain the baseline just like a manual reminder; known effects
        # remain native, and automatic mode may not guess the missing effect.
        state = request(page, "unpublished-condition-add", conditions_url, "POST",
                        {"conceptKey": "condition.qa-unpublished"}, 200)
        unpublished = next(x for x in state["conditions"] if x.get("ruleConceptKey") == "condition.qa-unpublished")
        assert primary("unpublished-condition-projection") == expected_primary
        view = request(page, "unpublished-condition-message", char_api + "/presentation")
        assert "unavailable conditions" in view["mechanicsMessage"], view["mechanicsMessage"]
        request(page, "unpublished-condition-remove", conditions_url + "/" + unpublished["id"], "DELETE")
        assert primary("unpublished-condition-removed-projection") == expected_primary
        page.reload()
        page.locator('[data-character-sheet-state="rich-character"]').wait_for()
        open_roll("ability:strength")
        roll_mode("automatic")
        expect(result).to_contain_text("Strength Check: d20")
        event("independent-primary-stats-through-manual-state-and-condition-removal", True)

        for key in ("skill.hide", "skill.move-silently"):
            request(page, "declare-task-" + key, char_api + "/state/rules-inputs", "PUT",
                    {"kind": "choice", "key": "native-skill-ability." + key,
                     "textValue": "dexterity"}, 200)

        # Exercise the saved-source integration with no source, each individual
        # source, and both. Duplicate Intimidation is not two proficiencies.
        life_url = char_api + "/life-experiences/draft"
        for label, upbringing, background, intimidation in (
                ("none", None, None, 2),
                ("upbringing", "upbringing.giant-foundling", None, 4),
                ("background", None, "background.soldier", 4),
                ("both", "upbringing.giant-foundling", "background.soldier", 4)):
            draft = request(page, "life-read-" + label, life_url)
            request(page, "life-save-" + label, life_url, "PUT",
                    {"expectedRevision": draft["revision"], "rulesetId": catalog["rulesetId"],
                     "fingerprint": fingerprint,
                     "proposal": {"upbringingId": upbringing, "backgroundId": background,
                                  "selections": {}, "startingItemIds": {}}}, 200)
            entries = {x["key"]: x for x in presentation("life-projection-" + label)["competencies"]["entries"]}
            assert entries["skill.intimidation"]["effectiveValue"] == intimidation, entries["skill.intimidation"]
            for key in ("skill.hide", "skill.move-silently"):
                assert entries[key]["effectiveValue"] == 2, entries[key]
            assert entries["competency.cooking"]["effectiveValue"] == 0, entries["competency.cooking"]
            assert entries["competency.cooking"]["activityCheckModifier"] == 2, entries["competency.cooking"]
        event("independent-life-experience-training-and-nested-skills", True)

        # Retained invalid choice evidence must not discard otherwise valid
        # fixed source benefits. It remains visible for explicit review.
        draft = request(page, "life-read-stale-choice", life_url)
        proposal = draft["proposal"]
        proposal["selections"]["upbringing.giant-foundling/stale-choice"] = ["skill.insight"]
        request(page, "life-save-stale-choice", life_url, "PUT",
                {"expectedRevision": draft["revision"], "rulesetId": catalog["rulesetId"],
                 "fingerprint": fingerprint, "proposal": proposal}, 200)
        entries = {x["key"]: x for x in presentation("life-projection-stale-choice")["competencies"]["entries"]}
        assert entries["skill.intimidation"]["effectiveValue"] == 4, entries["skill.intimidation"]
        assert entries["skill.insight"]["effectiveValue"] == 2, entries["skill.insight"]
        event("stale-life-choice-preserves-unaffected-training", True)

        for background in ("background.sage", "background.criminal"):
            draft = request(page, "street-raised-draft-" + background, life_url)
            selections = {
                "upbringing.street-raised/street-raised-formative-skill": ["skill.stealth"],
                "upbringing.street-raised/street-raised-community-competency": ["cooking"]
            }
            if background == "background.criminal":
                selections["upbringing.street-raised/street-raised-formative-skill/duplicate-skill"] = ["skill.hide"]
            request(page, "street-raised-save-" + background, life_url, "PUT",
                    {"expectedRevision": draft["revision"], "rulesetId": catalog["rulesetId"],
                     "fingerprint": fingerprint,
                     "proposal": {"upbringingId": "upbringing.street-raised", "backgroundId": background,
                                  "selections": selections, "startingItemIds": {}}}, 200)
            view = presentation("street-raised-projection-" + background)
            entries = {x["key"]: x for x in view["competencies"]["entries"]}
            assert entries["competency.cooking"]["effectiveValue"] == 1, entries["competency.cooking"]
            assert entries["competency.cooking"].get("training") is None, entries["competency.cooking"]
            assert entries["competency.cooking"]["activityCheckModifier"] == 3, entries["competency.cooking"]
            assert entries["skill.religion"]["effectiveValue"] == 4, entries["skill.religion"]
            if background == "background.sage":
                for key in ("skill.arcana", "skill.history"):
                    assert entries[key]["effectiveValue"] == 4, entries[key]
                assert any(feature["label"] == "Researcher" for feature in view["features"])
            else:
                assert entries["skill.hide"]["effectiveValue"] == 4, entries["skill.hide"]
                assert entries["skill.move-silently"]["effectiveValue"] == 2, entries["skill.move-silently"]
            assert any(feature["label"] == "Urban Navigation" for feature in view["features"])
        event("street-raised-sage-criminal-training-and-features", True)
        if os.environ.get("FEATURES_UI") == "1":
            page.goto(BASE + "/tools/character-sheet/characters/" + ids["direct"])
            page.locator('[data-sheet-section-tab="features"]').click(timeout=45000)
            panel = page.locator('[data-sheet-section="features"]')
            scroll = panel.locator('[data-sheet-scroll="features"]')
            search = panel.get_by_role("searchbox", name="Search features and traits")
            row = panel.locator('[data-feature-key]').filter(has_text="Urban Navigation").first
            expect(row).to_be_visible(timeout=45000)
            expect(panel.locator('[data-feature-group="life"]')).to_be_visible()
            # Hidden preceding categories must not contribute top separators
            # or padding. Check actual computed CSS, not only DOM visibility.
            all_groups = panel.locator('[data-feature-group]:visible')
            assert all_groups.count() >= 2
            assert all_groups.first.evaluate("(el) => getComputedStyle(el).borderTopWidth") == "0px"
            assert all_groups.nth(1).evaluate("(el) => getComputedStyle(el).borderTopWidth") == "1px"
            for category in all_groups.evaluate_all("(els) => els.map(el => el.getAttribute('data-feature-group'))"):
                panel.locator('[data-feature-filter="' + category + '"]').click()
                expect(all_groups).to_have_count(1)
                assert all_groups.first.evaluate("(el) => getComputedStyle(el).borderTopWidth") == "0px", category
                assert all_groups.first.evaluate("(el) => getComputedStyle(el).paddingTop") == "0px", category
            panel.locator('[data-feature-filter="all"]').click()
            search.fill("Urban Navigation")
            expect(all_groups).to_have_count(1)
            assert all_groups.first.evaluate("(el) => getComputedStyle(el).borderTopWidth") == "0px"
            search.fill("")
            event("feature-separators-only-between-visible-categories", True)
            # Make the overflow deterministic without fake records or fabricated
            # character grants. The height setting must be honored by the real UI.
            # Use a document-level setting so replacement of the panel during
            # tab changes exercises the same shared configuration.
            height_style = page.add_style_tag(content=".dd-primary-content { --dd-primary-max-height: 80px; }")
            assert scroll.evaluate("(el) => el.scrollHeight > el.clientHeight"), "Features viewport did not overflow"
            assert search.evaluate("(el) => !el.closest('[data-sheet-scroll]')"), "Toolbar is inside scroll viewport"
            search.fill("Urban Navigation")
            expect(row).to_be_visible()
            row.get_by_role("button", name="Urban Navigation", exact=True).click()
            card = row.locator('[data-floating-card]:popover-open')
            expect(card).to_be_visible()
            page.keyboard.press("Escape")
            expect(card).to_have_count(0)
            search.fill("not-a-real-feature-123")
            expect(panel.get_by_text("No features match these filters.", exact=True)).to_be_visible()
            search.fill("")
            # Every visible destination uses the same shared scroll body.
            # Verify a genuine scroll position survives navigation, rather
            # than just asserting the CSS property is present.
            expect(scroll).to_have_attribute("data-sheet-scroll-ready", "true")
            scroll.evaluate("(el) => { el.scrollTop = el.scrollHeight; }")
            saved_top = scroll.evaluate("(el) => el.scrollTop")
            assert saved_top > 0
            tabs = page.locator("[data-sheet-section-tab]").evaluate_all(
                "(nodes) => nodes.map(node => node.getAttribute('data-sheet-section-tab'))")
            assert set(tabs) == {"actions", "spells", "inventory", "features", "details", "notes"}, tabs
            for tab in tabs:
                if tab == "features":
                    continue
                page.locator('[data-sheet-section-tab="' + tab + '"]').click()
                body = page.locator('[data-sheet-scroll="' + tab + '"]')
                expect(body).to_be_visible()
                assert body.evaluate("(el) => getComputedStyle(el).maxHeight") == "80px"
                assert body.evaluate("(el) => getComputedStyle(el).overflowY") == "auto"
            page.locator('[data-sheet-section-tab="features"]').click()
            page.wait_for_function(
                "(top) => document.querySelector('[data-sheet-scroll=features]')?.scrollTop === top",
                arg=saved_top)
            # When the scrollport moves an invoker entirely out of view,
            # its top-layer card must close rather than float detached.
            scroll.evaluate("(el) => { el.scrollTop = 0; }")
            first = panel.locator('[data-feature-key] .dd-feature-row__name').first
            first.click()
            opened = panel.locator('[data-floating-card]:popover-open')
            expect(opened).to_be_visible()
            scroll.evaluate("(el) => { el.scrollTop = el.scrollHeight; }")
            assert first.evaluate("(el) => el.getBoundingClientRect().bottom <= el.closest('[data-sheet-scroll]').getBoundingClientRect().top")
            expect(opened).to_have_count(0)
            # Search and category persist while navigating away and back.
            search.fill("Urban Navigation")
            panel.locator('[data-feature-filter="life"]').click()
            page.locator('[data-sheet-section-tab="notes"]').click()
            page.locator('[data-sheet-section-tab="features"]').click()
            expect(search).to_have_value("Urban Navigation")
            expect(panel.locator('[data-feature-filter="life"]')).to_have_attribute("aria-pressed", "true")
            expect(row).to_be_visible()
            search.fill("")
            panel.locator('[data-feature-filter="all"]').click()
            height_style.evaluate("(el) => el.remove()")
            snapshot("functional-e-features-workspace")
            event("features-group-search-card-and-bounded-scroll", True)
            event("shared-tab-navigation-scroll-and-floating-card-restoration", True)





        def select_method(method_id):
            step("species")
            page.get_by_role("button", name="Construct a Custom Origin", exact=True).click()
            method = next(m for m in methods if m["reference"]["methodId"] == method_id)
            page.get_by_role("heading", name=method["name"], exact=True).locator("..").get_by_role(
                "button", name="Configure", exact=True).click()

        open_guided("red")
        select_method("biological")
        expect(page.get_by_text("No saved Biological draft.", exact=True)).to_be_visible()
        start = page.get_by_role("button", name="Start biological draft", exact=True)
        expect(start).to_be_enabled()
        snapshot("functional-e-fresh-biological")
        save_draft("red", start.click)
        expect(page.get_by_text("Draft saved", exact=True).first).to_be_visible()
        event("fresh-biological-draft-created", True)

        open_guided("mixed")
        select_method("construct-assembly")
        start = page.get_by_role("button", name="Start Construct draft", exact=True)
        save_draft("mixed", start.click)
        options = request(page, "native-components", API + "/native-rules/options?" + urlencode({
            "fingerprint": fingerprint, "category": "construct-component", "q": "", "limit": 100, "offset": 0}))["options"]
        part = next(x for x in options if x["id"] == "construct-component.structural-frame")
        card = page.locator(".dd-guided-browser").get_by_role("heading", name=part["name"], exact=True, level=3, include_hidden=True).locator("..")
        category = card.locator("..")
        category.locator("summary").first.click()
        expect(category).to_have_attribute("open", "")
        assembled = save_draft("mixed", lambda: card.get_by_role("button", name="Add component", exact=True).click())
        expect(category).to_have_attribute("open", "")
        expect(card).to_be_visible()
        event("construct-category-retained-after-save", True)
        event("construct-component-saved", len(assembled["draft"]["proposal"]["constructAssembly"]["components"]) == 1)
        snapshot("functional-e-construct-category")
        event("no-page-errors", not errors, errors)
        browser.close()


if __name__ == "__main__":
    fixture.run_browser = run_browser
    fixture.main()
