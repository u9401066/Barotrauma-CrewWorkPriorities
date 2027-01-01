"""Offline generation regressions. Run python -I -B tools/careplan/test_careplan.py."""

import copy
import json
import sys
import unittest
from unittest.mock import patch
from pathlib import Path
from xml.etree import ElementTree as ET


HERE = Path(__file__).resolve().parent
sys.dont_write_bytecode = True
sys.path.insert(0, str(HERE))
try:
    import generate
    from validate import validate
finally:
    sys.path.pop(0)


def step(plan, name):
    return next(row for row in plan["steps"] if row["id"] == name)


class CarePlanRegression(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.reviewed = json.loads((HERE / "neurotrauma/drain.json").read_text(encoding="utf-8"))
        cls.source = (HERE.parents[1] / "CrewWorkPriorities/Integrations/Neurotrauma/medical.xml").read_bytes()

    def setUp(self):
        self.plan = copy.deepcopy(self.reviewed)

    def rejected(self, bad, diagnostic):
        # Exercise both --plan and attempts to edit the checked-in reference in place.
        for ref in (self.reviewed, bad):
            with self.subTest(changed_reference=ref is bad):
                errors = validate(bad, ref)
                self.assertTrue(errors)
                if ref is self.reviewed:
                    self.assertTrue(any(diagnostic in text for text in errors), errors)
                else:
                    # A changed reference has no second source for a field-by-field diff.
                    self.assertTrue(any("reference" in text or "review index" in text for text in errors), errors)
                with self.assertRaises(ValueError):
                    generate.build(bad, ref, self.source)

    def test_reviewed_recipe_round_trips_real_medical_xml(self):
        self.assertEqual(validate(self.plan, self.reviewed), [])
        xml, review = generate.build(self.plan, self.reviewed)
        self.assertEqual(xml, self.source)
        self.assertIn(self.plan["sources"]["nt_drain"], review)
        self.assertIn("drain_pending", review)
        self.assertEqual(self.plan, self.reviewed)

    def test_review_index_alone_cannot_install_a_recipe(self):
        # Retain a valid, approved reference but remove its implementation.
        with patch.dict(generate.ADAPTERS, {}, clear=True):
            with self.assertRaisesRegex(ValueError, "no built-in adapter"):
                generate.build(self.plan, self.reviewed, self.source)

    def test_another_mod_cannot_select_an_adapter_or_write_output(self):
        import tempfile

        with tempfile.TemporaryDirectory() as tmp:
            folder = Path(tmp)
            proposal = folder / "proposed.json"
            out = folder / "review"
            self.plan["mod"] = "../../unexpected"
            proposal.write_text(json.dumps(self.plan), encoding="utf-8")
            with patch("sys.stderr") as err:
                status = generate.main(["--plan", str(proposal), "--out", str(out)])
            self.assertEqual(status, 1)
            self.assertIn("mod", str(err.write.call_args_list))
            self.assertFalse(out.exists())

    def test_rank_change_leaves_other_operations_and_shared_rules_intact(self):
        for rank in (3, 5):
            self.plan["rank"] = rank
            xml, _ = generate.build(self.plan, self.reviewed)
            root = ET.fromstring(self.source)
            root.find(".//Operation[@id='drain']").set("rank", str(rank))
            self.assertEqual(ET.tostring(root), ET.tostring(ET.fromstring(xml)))

    def test_editable_note_only_changes_the_review(self):
        step(self.plan, "needle")["note"] = "Temporary measure while preparing drainage."
        xml, review = generate.build(self.plan, self.reviewed)
        self.assertEqual(xml, self.source)
        self.assertIn("Temporary measure", review)

    def test_malformed_input_never_reaches_generation(self):
        for key, value, reason in (
            ("steps", None, "steps"), ("steps", [[]], "steps"), ("schema", True, "schema"),
            ("sources", [], "sources"), ("abort", {}, "abort"), ("unexpected", 1, "unreviewed"),
        ):
            with self.subTest(key=key, value=value):
                self.rejected({**self.plan, key: value}, reason)
        for value in (None, True, 4.0, "4", 2, 6):
            with self.subTest(rank=value):
                self.rejected({**self.plan, "rank": value}, "rank")
        for key, value in (("id", []), ("after", [{}]), ("verify", "ok"), ("note", " ")):
            with self.subTest(key=key, value=value):
                bad = copy.deepcopy(self.plan)
                step(bad, "drain")[key] = value
                self.rejected(bad, "ID" if key == "id" else key)

    def test_unreviewed_operation_target_or_limb(self):
        for key, value in (("operation", "transplant"), ("target", "tamponade"),
                           ("limb", "head"), ("mod", "other")):
            with self.subTest(key=key):
                self.rejected({**self.plan, key: value}, key)
        step(self.plan, "drain")["item"] = "needle"
        self.rejected(self.plan, "item")

    def test_missing_duplicate_or_unknown_step(self):
        self.plan["steps"].append(copy.deepcopy(step(self.plan, "drain")))
        self.rejected(self.plan, "duplicate step")
        self.plan["steps"][-1]["id"] = "extra"
        self.rejected(self.plan, "unknown step")
        self.plan["steps"].pop()
        self.plan["steps"].remove(step(self.plan, "close"))
        self.rejected(self.plan, "unknown dependency 'close'")

    def test_unknown_duplicate_skipped_or_cyclic_prerequisite(self):
        for deps, reason in ((["missing"], "unknown dependency"), (["observe"], "cycle"),
                             (["retract", "retract"], "duplicates"), (["clamp"], "after")):
            with self.subTest(after=deps):
                step(self.plan, "drain")["after"] = deps
                self.rejected(self.plan, reason)

    def test_out_of_order_steps(self):
        self.plan["steps"].reverse()
        self.rejected(self.plan, "prerequisite")

    def test_no_mandatory_needle_or_shortcut_to_observation(self):
        step(self.plan, "prepare")["after"] = ["needle"]
        self.rejected(self.plan, "optional branch")
        step(self.plan, "prepare")["after"] = ["assess"]
        step(self.plan, "observe")["after"] = ["needle"]
        self.rejected(self.plan, "after treatment and closure")

    def test_missing_preconditions_or_observed_results(self):
        for key, field, condition in (
            ("ventilate", "requires", "tank_condition>0"),
            ("prepare", "verify", "closer_available"),
            ("analgesia", "requires", "overdose_checked"),
            ("incise", "requires", "analgesia>=1|unconsciousness>=0.1"),
            ("retract", "requires", "safesurgery>=30|unconsciousness>=0.1"),
            ("drain", "requires", "retractedskin>=99"),
            ("drain", "verify", "pneumothorax<1"),
            ("close", "verify", "surgeryincision<=0.1"),
            ("observe", "verify", "oxygen_stable"),
        ):
            with self.subTest(key=key, condition=condition):
                bad = copy.deepcopy(self.plan)
                step(bad, key)[field].remove(condition)
                self.rejected(bad, "verify the target effect" if key == "drain" and field == "verify" else condition)

    def test_incision_requires_prior_pain_control_even_if_steps_are_in_order(self):
        step(self.plan, "incise")["after"] = ["prepare"]
        self.rejected(self.plan, "prior analgesia")

    def test_modified_reference_must_match_the_separate_review_index(self):
        # Same procedure and same code paths. Only an actual change to the
        # guard value exposes an implementation that trusts its own input.
        step(self.plan, "prepare")["requires"].remove("suture>=1")
        self.assertTrue(any("changed since review" in text for text in validate(self.plan, self.plan)))
        self.assertTrue(any("changed since review" in text for text in validate(copy.deepcopy(self.plan), self.plan)))

    def test_contradictory_guard(self):
        step(self.plan, "drain")["requires"].append("retractedskin<1")
        self.rejected(self.plan, "retractedskin<1")

    def test_temporary_decompression_cannot_end_care(self):
        step(self.plan, "needle")["verify"] = ["pneumothorax<1"]
        self.rejected(self.plan, "cannot claim the final effect")

    def test_abort_cannot_skip_closure_or_escalation(self):
        for key in ("after_open", "on_failure", "when_unsafe"):
            with self.subTest(field=key):
                bad = copy.deepcopy(self.plan)
                bad["abort"][key] = "done"
                self.rejected(bad, "abort." + key)

    def test_missing_forged_or_misattributed_evidence(self):
        for key in ("missing", "forged", "substituted"):
            with self.subTest(case=key):
                bad = copy.deepcopy(self.plan)
                if key == "missing":
                    del bad["sources"]["nt_drain"]
                elif key == "forged":
                    bad["sources"]["nt_drain"] = "https://example.invalid/reviewed"
                else:
                    step(bad, "drain")["sources"][0] = "nt_needle"
                self.rejected(bad, "source")

    def test_invalid_reference_cannot_approve_a_valid_proposal(self):
        bad_ref = copy.deepcopy(self.reviewed)
        bad_ref["abort"]["after_open"] = "done"
        self.assertTrue(validate(self.plan, bad_ref))
        with self.assertRaises(ValueError):
            generate.build(self.plan, bad_ref)

    def test_runtime_xml_drift_is_detected_before_generation(self):
        for path, key, value in (("SurgeryRules", "close", "needle"),
                                 ("Open[@item='advretractors']", "safe", "false"),
                                 ("Operation[@id='drain']/Do", "cures", "tamponade")):
            with self.subTest(path=path):
                root = ET.fromstring(self.source)
                root.find(".//" + path).set(key, value)
                with self.assertRaises(ValueError):
                    generate.build(self.plan, self.reviewed, ET.tostring(root, encoding="utf-8"))


if __name__ == "__main__":
    unittest.main()
