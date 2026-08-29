#!/usr/bin/env python3
"""Regenerates the synthetic evaluation PDFs in eval/dataset.

The PDFs are deliberately simple (single text layer, no compression) so they exercise the
server-side PDF text extractor deterministically. Real-world scanned documents follow the
vision-model path instead.
"""

import os

HEADER = b"%PDF-1.4\n"


def build_pdf(lines):
    """Builds a minimal single-page PDF with one text object, one line per entry."""
    content_parts = ["BT /F1 12 Tf 72 720 Td"]
    for index, line in enumerate(lines):
        if index > 0:
            content_parts.append("0 -20 Td")
        escaped = line.replace("\\", r"\\").replace("(", r"\(").replace(")", r"\)")
        content_parts.append(f"({escaped}) Tj")
    content_parts.append("ET")
    content = " ".join(content_parts).encode("latin-1")

    objects = []
    objects.append(b"<< /Type /Catalog /Pages 2 0 R >>")
    objects.append(b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
    objects.append(b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>")
    objects.append(b"<< /Length " + str(len(content)).encode() + b" >>\nstream\n" + content + b"\nendstream")
    objects.append(b"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>")

    out = bytearray(HEADER)
    offsets = []
    for number, body in enumerate(objects, start=1):
        offsets.append(len(out))
        out += f"{number} 0 obj\n".encode() + body + b"\nendobj\n"

    xref_offset = len(out)
    out += f"xref\n0 {len(objects) + 1}\n".encode()
    out += b"0000000000 65535 f \n"
    for offset in offsets:
        out += f"{offset:010d} 00000 n \n".encode()
    out += (
        f"trailer\n<< /Size {len(objects) + 1} /Root 1 0 R >>\nstartxref\n{xref_offset}\n%%EOF\n".encode()
    )
    return bytes(out)


DOCUMENTS = {
    "blood-test.pdf": [
        "City Central Laboratory",
        "Blood Test Report",
        "Patient sample collected: 2026-08-28",
        "Glucose: 5.7 mmol/L (reference range 3.9-5.6) - High",
        "Hemoglobin: 145 g/L (reference range 130-175) - Normal",
        "Creatinine: 68 umol/L (reference range 62-106) - Normal",
    ],
    "prescription.pdf": [
        "Westside Clinic - Prescription",
        "Date: 2026-08-20",
        "Medication: Amlodipine 5 mg",
        "Dosage instructions: once daily, oral",
        "Duration: 3 months",
    ],
    "outpatient-report.pdf": [
        "Outpatient Visit Summary",
        "Visit date: 2026-07-14",
        "Diagnosis: Seasonal allergic rhinitis, Active",
        "Known allergy: Penicillin, rash and hives, first identified 2019-03-01",
        "Plan: antihistamine during pollen season, follow up in 6 months",
    ],
}

EXPECTED = {
    "blood-test.pdf": {
        "description": "Blood test report with three numeric lab results",
        "candidates": [
            {
                "entryType": "LabResult",
                "fields": {
                    "testName": "Glucose",
                    "value": "5.7",
                    "unit": "mmol/L",
                    "referenceRange": "3.9-5.6",
                    "abnormalFlag": "High",
                    "observedAt": "2026-08-28",
                },
            },
            {
                "entryType": "LabResult",
                "fields": {
                    "testName": "Hemoglobin",
                    "value": "145",
                    "unit": "g/L",
                    "referenceRange": "130-175",
                    "abnormalFlag": "Normal",
                },
            },
            {
                "entryType": "LabResult",
                "fields": {
                    "testName": "Creatinine",
                    "value": "68",
                    "unit": "umol/L",
                    "abnormalFlag": "Normal",
                },
            },
        ],
    },
    "prescription.pdf": {
        "description": "Prescription with one medication",
        "candidates": [
            {
                "entryType": "Medication",
                "fields": {
                    "name": "Amlodipine",
                    "dose": "5 mg",
                    "frequency": "once daily",
                    "route": "oral",
                },
            }
        ],
    },
    "outpatient-report.pdf": {
        "description": "Outpatient summary with one condition and one allergy",
        "candidates": [
            {
                "entryType": "Condition",
                "fields": {"name": "Seasonal allergic rhinitis", "status": "Active", "diagnosedAt": "2026-07-14"},
            },
            {
                "entryType": "Allergy",
                "fields": {
                    "substance": "Penicillin",
                    "reaction": "rash and hives",
                    "identifiedAt": "2019-03-01",
                },
            },
        ],
    },
}


def main():
    base = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "eval", "dataset")
    os.makedirs(base, exist_ok=True)
    for name, lines in DOCUMENTS.items():
        path = os.path.join(base, name)
        with open(path, "wb") as handle:
            handle.write(build_pdf(lines))
        print(f"wrote {path}")

    import json

    with open(os.path.join(base, "expected.json"), "w") as handle:
        json.dump(EXPECTED, handle, indent=2, ensure_ascii=False)
        handle.write("\n")
    print(f"wrote {os.path.join(base, 'expected.json')}")


if __name__ == "__main__":
    main()
