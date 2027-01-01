"""Exercise rejected CWP medical.xml edits in memory against the reviewed plan."""

import copy
import json
from pathlib import Path
import sys
import unittest
from xml.etree import ElementTree as ET


HERE = Path(__file__).resolve().parent
sys.dont_write_bytecode = True
sys.path.insert(0, str(HERE))
try:
    import generate
finally:
    sys.path.pop(0)


class UnsafeXmlRegression(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.plan = json.loads((HERE / "neurotrauma/drain.json").read_text(encoding="utf-8"))
        cls.original = (HERE.parents[1] / "CrewWorkPriorities/Integrations/Neurotrauma/medical.xml").read_bytes()

    def setUp(self):
        self.root = ET.fromstring(self.original)
        self.pack = self.root.find("Pack[@mod='neurotrauma']")
        # Check the same XML serialization before introducing one fault.
        generate.build(self.plan, self.plan, ET.tostring(self.root, encoding="utf-8"))

    def reject(self):
        with self.assertRaises(ValueError):
            generate.build(self.plan, self.plan, ET.tostring(self.root, encoding="utf-8"))

    def test_inactive_or_contradictory_decompression(self):
        rows = self.pack.findall("Treat[@item='needle'][@affliction='pneumothorax']")
        self.assertCountEqual([row.get("fix") for row in rows], ["needlerenew", "!needlerenew"])
        for row in rows:
            for name, value in (("effect", "0"), ("requires", "retractedskin")):
                with self.subTest(branch=row.get("fix"), name=name):
                    attrs = row.attrib.copy()
                    try:
                        row.set(name, value)
                        self.reject()
                    finally:
                        row.attrib = attrs

    def test_ventilation_cannot_forbid_its_indication(self):
        self.pack.find("Treat[@item='bvm'][@affliction='respiratoryarrest']").set("forbids", "respiratoryarrest")
        self.reject()

    def test_shared_surgery_rules_cannot_depend_on_needle_setting(self):
        self.pack.find("SurgeryRules").set("fix", "!needlerenew")
        self.reject()

    def test_operation_ids_are_case_and_space_insensitive_in_game(self):
        other = copy.deepcopy(self.pack.find("Operation[@id='drain']"))
        other.set("id", " DRAIN ")
        self.pack.append(other)
        self.reject()

    def test_extra_treatment_cannot_hide_in_a_list_of_indications(self):
        other = copy.deepcopy(self.pack.find("Treat[@item='drainage'][@affliction='pneumothorax']"))
        other.set("affliction", "pneumothorax,tamponade")
        other.attrib.pop("requires")
        self.pack.append(other)
        self.reject()

    def test_station_cannot_substitute_an_unrelated_state(self):
        row = self.pack.find("Station")
        for name, value in (("state", "stasis"), ("ventilation", "pneumothorax")):
            with self.subTest(field=name):
                original = row.get(name)
                try:
                    row.set(name, value)
                    self.reject()
                finally:
                    row.set(name, original)

    def test_bed_cannot_exclude_the_respiratory_arrest_it_serves(self):
        self.pack.find("Bed[@kind='ventilate']").set("forbids", "respiratoryarrest")
        self.reject()

    def test_unconditional_avoid_blocks_the_reviewed_ventilation_item(self):
        ET.SubElement(self.pack, "Avoid", item="bvm", why="disabled item")
        self.reject()

    def test_hold_cannot_block_the_target_condition(self):
        ET.SubElement(self.pack, "Hold", affliction="pneumothorax", why="no treatment")
        self.reject()

    def test_namespaced_duplicate_is_visible_to_the_game_by_local_name(self):
        other = copy.deepcopy(self.pack.find("Treat[@item='drainage'][@affliction='pneumothorax']"))
        other.tag = "{urn:example}Treat"
        other.attrib.pop("requires")
        self.pack.append(other)
        self.reject()


if __name__ == "__main__":
    unittest.main()
