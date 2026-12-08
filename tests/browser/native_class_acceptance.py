"""Exact candidate, disposable browser/Site/Sheet/Core/PostgreSQL acceptance.

All build and gameplay writes use ordinary authenticated owner APIs or controls.
Do not run against deployed services. No service-to-service signing keys or
synthetic earned receipts are installed. This is an acceptance regression for
the established Site-delegated deployment architecture.
"""
import json
import os
import uuid
from playwright.sync_api import expect, sync_playwright
import pillar2_acceptance as fixture

BASE, API, OUT = fixture.BASE, fixture.API, fixture.OUT
event, request = fixture.expect_event, fixture.request_on_page


def run_browser():
    # Deliberately clear inherited signing configuration as well as avoiding
    # fixture-generated secrets. The tested features must work without them.
    for key in ("CharacterAuthority__MagicSigningKey", "CharacterAuthority__RestSigningKey",
                "CharacterAuthority__LifeExperiencesSigningKey", "OriginCreationAuthority__SharedKey"):
        os.environ.pop(key, None)
    os.environ["CharacterAuthority__OpenSpellAccess"] = "false"
    os.environ["CharacterAuthority__SpellAcquisitionWindow"] = "current-earned-level"
    os.environ["CharacterAuthority__OrdinaryAdvancementBalancePolicy"] = "preserve-remaining"
    os.environ["CharacterAuthority__LocalCastingTablePolicy"] = "owner-table-local-immediate-v1"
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

        group = os.environ.get("NATIVE_CLASS_ACCEPTANCE_GROUP", "default")
        scenarios = {
            "default": [("direct", "Bard", "cooking", "patisserie"),
                        ("mixed", "Bard", "painting", "quadratura"),
                        ("red", "Bard", "singing", "chanting"), ("human", "Warlock", None, None)],
            "cooking": [("direct", "Bard", "cooking", "slow-cooking"),
                        ("mixed", "Bard", "cooking", "fast-food"), ("red", "Bard", "cooking", "patisserie")],
            "painting": [("direct", "Bard", "painting", "quadratura"), ("mixed", "Bard", "painting", "cubism"),
                         ("red", "Bard", "painting", "futurism"), ("human", "Bard", "painting", "thinner")],
            "singing": [("direct", "Bard", "singing", "chanting"), ("mixed", "Bard", "singing", "throat-singing"),
                        ("red", "Bard", "singing", "a-cappella")],
            "warlock": [("human", "Warlock", None, None)],
            "ordinary-attacks": [("direct", "Warlock", None, None),
                                 ("red", "Bard", "cooking", "patisserie")],
        }
        for fixture_id, class_name, expression, specialization in scenarios[group]:
            label = (expression if group == "default" else specialization) or "warlock"
            specialization_id = "artistic-specialization.bard." + specialization if specialization else None
            extra_spells = set()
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
                pending = [c for c in choices if c["kind"] in ("class-skill-proficiency", "skill-duplicate-replacement",
                                                    "class-equipment-proficiency", "equipment-duplicate-replacement")
                           and c["state"] != "resolved"]
                if not pending:
                    break
                choice = pending[0]
                used = {c.get("selectedValue") for c in choices if c["groupKey"] == choice["groupKey"]}
                eligible = [o for o in choice["options"] if o["value"] not in used]
                option = next((o for o in eligible if choice["kind"] == "class-equipment-proficiency" and
                               o["value"] == "equipment.weapon.battleaxe"), eligible[0])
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

            # Real inventory occurrence, not a fabricated qualification or
            # direct database update. The same item is checked before and
            # after its specialization milestone and after unrelated writes.
            qualified_item = None
            if specialization in ("slow-cooking", "fast-food"):
                # Chain Mail is medium armor in the current catalog and Bard already trains it.
                # Full Plate is heavy and isolates the Slow Cooking level-three grant.
                item_key = "baseitem.plate-armor" if specialization == "slow-cooking" else "baseitem.greataxe"
                inventory = request(page, label + "-item-add", api + "/state/inventory", "POST", {"conceptKey": item_key})
                qualified_item = next(i["id"] for i in inventory["inventoryItemOccurrences"] if i["ruleConceptKey"] == item_key)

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
                if expression:
                    event(label + "-expression-visible-" + str(level), any(
                        f["key"] == "artistic-expression.bard." + expression for f in mechanics.get("features", [])))
                    event(label + "-actions-visible-" + str(level), bool(mechanics.get("actions")))
                    features = {f["key"]: f for f in mechanics.get("features", [])}
                    event(label + "-specialization-milestone-" + str(level),
                          (specialization_id in features) == (level >= 3))
                    improvement_id = "artistic-specialization-feature.bard." + specialization + "-level-6"
                    event(label + "-improvement-milestone-" + str(level),
                          (improvement_id in features) == (level >= 6))
                    if level >= 3:
                        spec = features[specialization_id]
                        event(label + "-specialization-provenance-" + str(level),
                              spec["parentFeatureId"] == "artistic-expression.bard." + expression and
                              spec["classOccurrenceId"].lower() == entry.lower() and spec["acquisitionLevel"] == 3 and
                              spec["decisionAcquisitionLevel"] == 3)
                    if level >= 6:
                        improvement = features[improvement_id]
                        event(label + "-improvement-provenance-" + str(level),
                              improvement["parentFeatureId"] == specialization_id and improvement["acquisitionLevel"] == 6 and
                              improvement["classOccurrenceId"].lower() == entry.lower() and
                              improvement["decisionAcquisitionLevel"] == 3 and any(
                                  e["key"].startswith("execution-dependency.") for e in improvement.get("effects", [])))
                    if qualified_item:
                        facts = next(i for i in mechanics["inventory"]["itemOccurrences"]
                                     if i["occurrenceId"].lower() == qualified_item.lower())
                        coverage = next(f["value"] for f in facts["facts"] if f["key"] == "equipment-proficiency")
                        attributed = any(a["label"] == specialization_id for a in facts.get("sourceAttributions", []))
                        event(label + "-equipment-coverage-" + str(level),
                              coverage == ("Proficient" if level >= 3 else "Unresolved") and attributed == (level >= 3),
                              {"coverage": coverage, "specializationAttribution": attributed,
                               "sourceAttributions": facts.get("sourceAttributions", [])})
                return access

            def acquire(access, opportunity, spell, suffix):
                request(page, f"{label}-acquire-{suffix}", api + "/state/magic/acquisition", "POST", {
                    "eventId": "acceptance:" + str(uuid.uuid4()), "opportunityId": opportunity["id"],
                    "occurrenceId": entry, "spellId": spell, "expectedRevision": access["revision"]})
                return request(page, f"{label}-access-{suffix}", api + "/state/magic/access")

            def record_payment(access, spell, tier, suffix):
                grant = next(e for e in access["entitlements"] if e["spellId"] == spell)
                event(label + "-table-payment-available-" + suffix, access["tablePaymentAvailable"])
                intent = {"eventId": "acceptance-payment:" + str(uuid.uuid4()), "grantId": grant["grantId"],
                          "occurrenceId": entry, "spellId": spell, "method": grant["compatibleMethods"][0],
                          "actualTier": tier, "expectedRevision": access["revision"], "completedAtTable": True}
                route = api + "/state/magic/table-payment"
                state = request(page, label + "-spell-payment-" + suffix, route, "POST", intent)
                request(page, label + "-spell-payment-replay-" + suffix, route, "POST", intent, expected=409)
                return state

            access = verify_level(1)
            if group == "ordinary-attacks":
                inventory_url = api + "/state/inventory"
                def add_item(key):
                    result = request(page, label + "-add-" + key, inventory_url, "POST", {"conceptKey": key})
                    return next(i["id"] for i in result["inventoryItemOccurrences"]
                                if i["ruleConceptKey"] == key)
                def equip(item, enabled, armor=False, size=0, expected=200):
                    data = {"quantity": 1, "isCarried": True, "isEquipped": enabled,
                            "isAttuned": False, "containerOccurrenceId": None}
                    if armor:
                        data.update(armorManufacturedSizeIndex=size)
                    request(page, label + "-equip-" + item, inventory_url + "/" + item, "PUT", data, expected=expected)
                club = add_item("baseitem.club")
                sword = add_item("baseitem.longsword")
                mail = add_item("baseitem.chain-mail")
                plate = add_item("baseitem.plate-armor")
                equip(club, True)
                equip(sword, True)

                def verify_accuracy(suffix, armor_adjustment):
                    mechanics = request(page, label + "-accuracy-" + suffix, api + "/presentation")["mechanics"]
                    for item, base in ((club, 2), (sword, 2 if expression else 0)):
                        row = next(a for a in mechanics["actions"] if a.get("sourceOccurrenceId") == item.lower())
                        accuracy = row.get("ordinaryAccuracy") or {}
                        options = accuracy.get("options") or []
                        event(label + "-weapon-" + suffix + "-" + item,
                              row["actionStatus"] == "partial" and
                              (accuracy.get("status") == "resolved" and len(options) == 1 and
                               options[0]["modifier"] == base + armor_adjustment and
                               options[0]["armorAdjustment"] == armor_adjustment), row)
                    if not expression:
                        spell_access = request(page, label + "-spell-accuracy-" + suffix, api + "/state/magic/access")
                        grant = next(e for e in spell_access["entitlements"] if e["spellId"] == "spell.eldritch-blast")
                        accuracy = grant.get("attackAccuracy") or {}
                        event(label + "-spell-" + suffix, grant["attackProfileStatus"] == "attack" and
                              accuracy.get("modifier") == 3 + armor_adjustment and
                              accuracy.get("armorAdjustment") == armor_adjustment and
                              accuracy.get("governingAbility") == "charisma", grant)
                    return mechanics

                verify_accuracy("no-armor", 0)
                # Old occurrences have no stored size override. The authored size
                # must resolve all five ACs without a declaration or migration guess.
                equip(mail, True)
                legacy = verify_accuracy("catalog-sized-mail", 0 if expression else -3)
                assert {d["key"] for d in legacy["defenses"]["values"]} == {
                    "ac.base", "ac.normal", "ac.touch", "ac.flat-footed", "ac.touch-flat-footed"}, legacy
                equip(mail, True, armor=True)
                verify_accuracy("mail", 0 if expression else -3)
                equip(mail, False, armor=True)
                equip(plate, True, armor=True)
                verify_accuracy("plate", -3)

                # Exercise the actual roll controls, not only the JSON values.
                before = request(page, label + "-before-rolls", api + "/state")
                before_revision = request(page, label + "-before-rolls-access", api + "/state/magic/access")["revision"]
                page.reload()
                page.locator('[data-character-sheet-state="rich-character"]').wait_for()
                page.locator('[data-sheet-section-tab="actions"]').click()
                weapon = page.locator('[data-action-row-key="weapon:' + club.lower() + '"]')
                weapon.locator('[data-action-roll]').click()
                weapon.locator('[data-action-roll-mode="automatic"]').click()
                expect(weapon.locator('[data-action-roll-result]')).to_contain_text("=")
                page.screenshot(path=str(OUT / (label + "-ordinary-weapon-roll.png")), full_page=True)
                page.keyboard.press("Escape")
                if not expression:
                    page.locator('[data-sheet-section-tab="spells"]').click()
                    page.get_by_role("button", name="Verified spell access", exact=True).click()
                    card = page.locator("[data-verified-magic-access]")
                    spell = card.locator('[data-spell-attack-grant]').filter(has_text="ranged spell attack")
                    expect(spell).to_have_count(1)
                    spell.locator('[data-spell-attack-mode="automatic"]').click()
                    expect(spell.locator('[data-spell-attack-result]')).to_contain_text("=")
                    page.screenshot(path=str(OUT / (label + "-ordinary-spell-roll.png")), full_page=True)
                after = request(page, label + "-after-rolls", api + "/state")
                after_revision = request(page, label + "-after-rolls-access", api + "/state/magic/access")["revision"]
                event(label + "-ordinary-rolls-no-mutation", before == after and before_revision == after_revision)
                # Size incompatibility is projected independently of training.
                equip(plate, True, armor=True, size=2)
                incompatible = request(page, label + "-incompatible-size", api + "/presentation")
                assert {d["key"] for d in incompatible["mechanics"]["defenses"]["values"]} == {"ac.base"}, incompatible
                equip(plate, True, armor=True, size=0)
                verify_accuracy("restored-compatible-size", -3)
                equip(plate, False, armor=True)
                verify_accuracy("removed", 0)
                page.reload()
                page.locator('[data-character-sheet-state="rich-character"]').wait_for()
                verify_accuracy("reloaded", 0)
                # A stowed attuned item may provide uncomposed effects even
                # when it does not count as worn armor.
                custom = request(page, label + "-custom-item", inventory_url, "POST",
                                 {"customName": "Unreviewed attuned item", "quantity": 1})
                custom_id = next(i["id"] for i in custom["inventoryItemOccurrences"]
                                 if i.get("customName") == "Unreviewed attuned item")
                verify_accuracy("stowed-custom", 0)
                request(page, label + "-attune-custom", inventory_url + "/" + custom_id, "PUT",
                        {"quantity": 1, "isCarried": True, "isEquipped": False, "isAttuned": True,
                         "containerOccurrenceId": None})
                mechanics = request(page, label + "-attuned-unmodeled", api + "/presentation")["mechanics"]
                event(label + "-unmodeled-attunement-withholds-accuracy", all(
                    (a.get("ordinaryAccuracy") or {}).get("status") != "resolved"
                    for a in mechanics["actions"] if a.get("sourceOccurrenceId")))
                if not expression:
                    access = request(page, label + "-attuned-spell-access", api + "/state/magic/access")
                    blast = next(e for e in access["entitlements"] if e["spellId"] == "spell.eldritch-blast")
                    event(label + "-unmodeled-attunement-withholds-spell-accuracy", not blast.get("attackAccuracy"))
                request(page, label + "-remove-custom", inventory_url + "/" + custom_id, "DELETE")
                verify_accuracy("attunement-removed", 0)
                continue
            # Acquire a genuine offered spell and verify the persisted decision.
            offered = next((o for o in access.get("opportunities", []) if o["operation"] == 0 and o["candidates"]
                            and o["category"] == 1), None)
            assert offered is not None, (label, access)
            spell = offered["candidates"][0]["spellId"]
            acquire(access, offered, spell, "first-spell")
            page.reload()
            page.locator('[data-character-sheet-state="rich-character"]').wait_for()
            access = request(page, label + "-spell-reload", api + "/state/magic/access")
            event(label + "-spell-persisted", any(e["spellId"] == spell and e["acquisitionEventId"]
                  for e in access.get("entitlements", [])))
            if expression:
                state = record_payment(access, spell, 1, "ordinary")
                balance = next(r for r in state["rulesInputs"] if r["key"] == "native-magic.ordinary-state")
                event(label + "-ordinary-points-spent", json.loads(balance["textValue"])["points"] == 2)
                access = request(page, label + "-access-before-ordinary-rest", api + "/state/magic/access")
                event(label + "-ordinary-rest-available", access["tableOrdinaryRestAvailable"])
                rest = {"eventId": "acceptance-ordinary-rest:" + str(uuid.uuid4()),
                        "expectedRevision": access["revision"], "completedLongRest": True}
                route = api + "/state/magic/ordinary-rest"
                state = request(page, label + "-ordinary-rest", route, "POST", rest)
                balance = next(r for r in state["rulesInputs"] if r["key"] == "native-magic.ordinary-state")
                event(label + "-ordinary-points-recovered", json.loads(balance["textValue"])["points"] == 4)
                request(page, label + "-ordinary-rest-replay", route, "POST", rest, expected=409)
            else:
                event("warlock-fixed-eldritch-blast", any(
                    e["spellId"] == "spell.eldritch-blast" and e["paymentRoute"] == "at-will"
                    and e["acquisitionEventId"] is None for e in access.get("entitlements", [])))
                # Exercise the existing table-adjudicated independent resource
                # transition; this is not an automated cast or effect.
                request(page, "warlock-pact-current", api + "/state/rules-inputs", "PUT",
                        {"kind": "resource", "key": "resource.pact-magic", "integerValue": 1})
                access = request(page, "warlock-pact-initialized", api + "/state/magic/access")
                state = record_payment(access, spell, 1, "pact")
                event("warlock-pact-spent", any(r["key"] == "resource.pact-magic" and r["integerValue"] == 0
                                            for r in state["rulesInputs"]))
                recovered = request(page, "warlock-pact-recover", api + "/state/resources/resolve", "POST",
                                    {"resourceId": "resource.pact-magic", "rest": "short-rest"})
                event("warlock-pact-recovered", recovered["resolution"]["current"] == 1)
                event("warlock-independent-pact-payment-route", any(
                    e["spellId"] == spell and e["paymentRoute"] == "pact-magic"
                    for e in access.get("entitlements", [])), access.get("entitlements"))

            for level in range(2, 21):
                body = {"classAdvancementEntryId": entry, "expectedClassLevel": level - 1,
                        "hitDieValue": 5, "selectedOptions": {}}
                if specialization_id and level == 3:
                    key = "native-decision.class.bard.specialization"
                    wrong = "quadratura" if expression == "cooking" else "slow-cooking"
                    rejected = request(page, label + "-cross-expression", api + "/advancement/preview", "POST",
                                       dict(body, selectedOptions={key: "artistic-specialization.bard." + wrong}))
                    event(label + "-cross-expression-blocked", not rejected["canApply"], rejected.get("blockingConflicts"))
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
                    if specialization_id and choice["choiceKey"] == "native-decision.class.bard.specialization":
                        body["selectedOptions"][choice["choiceKey"]] = next(
                            o["value"] for o in candidates if o["value"] == specialization_id)
                    else:
                        body["selectedOptions"][choice["choiceKey"]] = candidates[0]["value"]
                else:
                    raise AssertionError(plan)
                if specialization_id and level in (3, 6):
                    event(label + "-preview-earned-feature-" + str(level), any(
                        c["kind"] == "resulting-feature" for c in plan["changes"]))
                    if level == 3:
                        event(label + "-preview-equipment-" + str(level), any(
                            c["kind"] == "resulting-equipment-proficiency" for c in plan["changes"]) ==
                            (specialization in ("slow-cooking", "fast-food")))
                        event(label + "-preview-spell-grant-" + str(level), any(
                            c["kind"] == "resulting-spell-acquisition" for c in plan["changes"]) == (specialization == "patisserie"))
                    else:
                        event(label + "-no-level-six-reselection", not any(
                            c["choiceKey"] == "native-decision.class.bard.specialization" for c in plan["requiredChoices"]))
                request(page, f"{label}-apply-{level}", api + "/advancement/apply", "POST", body)
                access = verify_level(level)
                if specialization == "patisserie" and level == 3:
                    extra = [o for o in access["opportunities"] if o.get("grantSourceId") == specialization_id]
                    event("patisserie-two-earned-opportunities", len(extra) == 2 and all(
                        o["operation"] == 0 and o["category"] == 1 and o.get("grantOccurrenceId") for o in extra))
                    grant_occurrence = extra[0]["grantOccurrenceId"]
                    event("patisserie-shared-source-occurrence", all(o["grantOccurrenceId"] == grant_occurrence for o in extra))
                    for i in range(2):
                        offer = next(o for o in access["opportunities"] if o.get("grantSourceId") == specialization_id)
                        selected_spell = offer["candidates"][0]["spellId"]
                        extra_spells.add(selected_spell)
                        access = acquire(access, offer, selected_spell, "patisserie-" + str(i + 1))
                    event("patisserie-consumed-opportunities", not any(
                        o.get("grantSourceId") == specialization_id for o in access["opportunities"]))
                    page.reload()
                    page.locator('[data-character-sheet-state="rich-character"]').wait_for()
                    access = request(page, "patisserie-reloaded-access", api + "/state/magic/access")
                if specialization == "patisserie" and level >= 3:
                    event("patisserie-persisted-provenance-" + str(level), len(extra_spells) == 2 and extra_spells == {
                        e["spellId"] for e in access["entitlements"] if e.get("acquisitionGrantSourceId") == specialization_id
                        and e.get("acquisitionGrantOccurrenceId") == grant_occurrence and e["acquisitionEventId"]})
                if expression is None and level in (11, 13, 15, 17):
                    offer = next(o for o in access["opportunities"] if o["category"] == 2 and o["operation"] == 0)
                    tier = offer["maximumAccessLevel"]
                    arcanum = offer["candidates"][0]["spellId"]
                    access = acquire(access, offer, arcanum, f"arcanum-{tier}")
                    event(f"warlock-arcanum-{tier}-earned", any(e["spellId"] == arcanum and
                        e["paymentRoute"] == "mystic-arcanum" for e in access["entitlements"]))
                    key = f"resource.mystic-arcanum.{tier}"
                    request(page, f"warlock-arcanum-{tier}-initialize", api + "/state/rules-inputs", "PUT",
                            {"kind": "resource", "key": key, "integerValue": 1})
                    access = request(page, f"warlock-arcanum-{tier}-access", api + "/state/magic/access")
                    state = record_payment(access, arcanum, tier, f"arcanum-{tier}")
                    event(f"warlock-arcanum-{tier}-spent", any(
                        r["key"] == key and r["integerValue"] == 0 for r in state["rulesInputs"]))
                    recovered = request(page, f"warlock-arcanum-{tier}-recover", api + "/state/resources/resolve", "POST",
                                        {"resourceId": key, "rest": "long-rest"})
                    event(f"warlock-arcanum-{tier}-recovered", recovered["resolution"]["current"] == 1)
                if level in (2, 3, 6, 9, 20):
                    page.reload()
                    page.locator('[data-character-sheet-state="rich-character"]').wait_for()
                    if specialization_id and level in (3, 6):
                        page.locator('[data-sheet-section-tab="features"]').click(timeout=45000)
                        row = page.locator('[data-feature-key="' + specialization_id + '"]')
                        expect(row).to_have_attribute("data-feature-parent", "artistic-expression.bard." + expression)
                        if level == 6:
                            improvement = page.locator('[data-feature-key="artistic-specialization-feature.bard.' + specialization + '-level-6"]')
                            expect(improvement).to_have_attribute("data-feature-parent", specialization_id)
                    page.screenshot(path=str(OUT / f"{label}-level-{level}.png"), full_page=True)
            event(label + "-twenty-earned-levels", True)
            if specialization == "patisserie":
                page.get_by_role("tab", name="Spells", exact=True).click()
                page.get_by_role("button", name="Verified spell access", exact=True).click()
                card = page.locator("[data-verified-magic-access]")
                expect(card.locator('[data-acquisition-grant-source="artistic-specialization.bard.patisserie"]')).to_have_count(2)
                with page.expect_response(lambda r: r.request.method == "POST" and
                                          r.url.endswith("/magic/table-payment")) as payment:
                    card.get_by_role("button", name="Record completed spell payment", exact=True).click()
                event("cooking-table-payment-control", payment.value.ok)
                with page.expect_response(lambda r: r.request.method == "POST" and
                                          r.url.endswith("/magic/ordinary-rest")) as recovery:
                    card.get_by_role("button", name="Recover ordinary spell resources after a Long Rest", exact=True).click()
                event("cooking-ordinary-rest-control", recovery.value.ok)
                balance = next(row for row in recovery.value.json()["rulesInputs"]
                               if row["key"] == "native-magic.ordinary-state")
                event("cooking-level-20-points-restored", json.loads(balance["textValue"])["points"] == 64)
        event("no-browser-errors", not errors, errors)
        browser.close()


if __name__ == "__main__":
    fixture.run_browser = run_browser
    fixture.main()
