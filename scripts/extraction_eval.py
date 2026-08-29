#!/usr/bin/env python3
"""Extraction evaluation runner (spec §39).

Runs the real extraction pipeline (server-side PDF text extraction + the configured AI
provider) over the synthetic documents in eval/dataset and scores:

- schema validity: every run completed and produced parseable candidates
- field correctness: expected fields match the extracted candidates verbatim
  (whitespace/case-insensitive; dates compared by calendar day)
- missing values: expected entries/fields the model failed to extract
- hallucinated values: extracted fields that contradict or go beyond the expected set

Usage:
  python3 scripts/extraction_eval.py [--lenient] [--api-url http://localhost:8080]

Requires the API to be running (start it with AI credentials configured, e.g. after
`set -a; source .env; set +a`). Exits non-zero on any missing/incorrect field unless
--lenient is passed.
"""

import argparse
import glob
import http.client
import http.cookiejar
import json
import os
import re
import sys
import urllib.parse
import uuid

DATASET_DIR = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "eval", "dataset")


def load_env_file(path=".env"):
    """Minimal .env loader so the eval can run the same way the app is configured."""
    if not os.path.exists(path):
        return
    with open(path) as handle:
        for line in handle:
            line = line.strip()
            if not line or line.startswith("#") or "=" not in line:
                continue
            key, _, value = line.partition("=")
            os.environ.setdefault(key.strip(), value.strip().strip('"').strip("'"))


class Api:
    def __init__(self, base_url):
        self.base = base_url.rstrip("/")
        parsed = urllib.parse.urlparse(self.base)
        self.connection = http.client.HTTPConnection(parsed.host, parsed.port or 80)
        self.cookies = http.cookiejar.CookieJar()
        self.opener = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(self.cookies))

    def request(self, method, path, body=None, headers=None, raw_body=None):
        headers = dict(headers or {})
        payload = raw_body
        if body is not None:
            payload = json.dumps(body).encode()
            headers.setdefault("Content-Type", "application/json")
        request = urllib.request.Request(self.base + path, data=payload, method=method, headers=headers)
        try:
            with self.opener.open(request) as response:
                return response.status, response.read()
        except urllib.error.HTTPError as error:
            return error.code, error.read()

    def login(self, username, password):
        self.request("POST", "/api/auth/login", {"username": username, "password": password})

    def upload_document(self, file_path):
        boundary = "eval-" + uuid.uuid4().hex
        with open(file_path, "rb") as handle:
            file_bytes = handle.read()
        file_name = os.path.basename(file_path)
        parts = [
            f"--{boundary}\r\n"
            f'Content-Disposition: form-data; name="file"; filename="{file_name}"\r\n'
            "Content-Type: application/pdf\r\n\r\n".encode() + file_bytes + b"\r\n",
            f"--{boundary}\r\n"
            'Content-Disposition: form-data; name="documentType"\r\n\r\nLabReport\r\n'.encode(),
            f"--{boundary}\r\n"
            'Content-Disposition: form-data; name="source"\r\n\r\nOriginalScan\r\n'.encode(),
            f"--{boundary}\r\n--{boundary}--\r\n".encode(),
        ]
        body = b"".join(parts)
        headers = {"Content-Type": f"multipart/form-data; boundary={boundary}"}
        status, data = self.request("POST", "/api/documents", raw_body=body, headers=headers)
        if status != 201:
            raise RuntimeError(f"upload failed with {status}: {data[:200]}")
        return json.loads(data)["id"]

    def extract(self, document_id):
        status, data = self.request("POST", f"/api/documents/{document_id}/extract")
        if status != 200:
            raise RuntimeError(f"extract failed with {status}: {data[:300]}")
        return json.loads(data)

    def pending_candidates(self):
        status, data = self.request("GET", "/api/extraction-candidates?status=Pending")
        if status != 200:
            raise RuntimeError(f"candidate list failed with {status}")
        return json.loads(data)["items"]


def normalize(value):
    if value is None:
        return ""
    return re.sub(r"\s+", " ", str(value).strip()).casefold()


def normalize_date(value):
    match = re.match(r"^(\d{4})-(\d{2})-(\d{2})", normalize(value))
    return match.group(0) if match else normalize(value)


DATE_FIELDS = {"observedAt", "startedAt", "endedAt", "diagnosedAt", "identifiedAt"}


def field_matches(name, expected, actual):
    if name in DATE_FIELDS:
        return normalize_date(expected) == normalize_date(actual)
    return normalize(expected) == normalize(actual)


def score_document(expected_doc, extracted_candidates, run):
    report = {
        "schemaValid": run.get("status") == "Completed",
        "expectedEntries": len(expected_doc["candidates"]),
        "extractedEntries": len(extracted_candidates),
        "correctFields": 0,
        "incorrectFields": [],
        "missingEntries": 0,
        "hallucinatedEntries": [],
    }

    pool = list(extracted_candidates)
    for expected in expected_doc["candidates"]:
        match = None
        for candidate in pool:
            if candidate["entryType"] != expected["entryType"]:
                continue
            fields = candidate.get("payload") or {}
            if all(field_matches(name, value, fields.get(name)) for name, value in expected["fields"].items()):
                match = candidate
                break
        if match is None:
            # distinguish missing entry vs incorrect fields on an entry of the same type
            same_type = [c for c in pool if c["entryType"] == expected["entryType"]]
            if same_type:
                extracted_fields = same_type[0].get("payload") or {}
                for name, value in expected["fields"].items():
                    if not field_matches(name, value, extracted_fields.get(name)):
                        report["incorrectFields"].append(
                            f"{expected['entryType']}.{name}: expected '{value}', got '{extracted_fields.get(name, '')}'"
                        )
            else:
                report["missingEntries"] += 1
            continue

        pool.remove(match)
        report["correctFields"] += len(expected["fields"])

        # hallucinated fields: extra non-empty fields on a matched entry
        for name, value in (match.get("payload") or {}).items():
            if name not in expected["fields"] and normalize(value):
                report["hallucinatedEntries"].append(f"{expected['entryType']}.{name} = '{value}'")

    for leftover in pool:
        report["hallucinatedEntries"].append(f"unexpected {leftover['entryType']}: {leftover['displayName']}")

    expected_fields = sum(len(c["fields"]) for c in expected_doc["candidates"])
    total = expected_fields + report["missingEntries"] * 3  # missing entries weigh like a few fields
    report["fieldAccuracy"] = round(report["correctFields"] / total, 3) if total else 1.0
    return report


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--lenient", action="store_true", help="exit 0 even when fields are missing/incorrect")
    parser.add_argument("--api-url", default=os.environ.get("PHR_API_URL", "http://localhost:8080"))
    args = parser.parse_args()

    load_env_file()
    username = os.environ.get("Auth__Username", "admin")
    password = os.environ.get("Auth__Password", "changeme")
    api_key = os.environ.get("Ai__ApiKey", "")

    if not api_key:
        print("error: Ai__ApiKey is not set. Copy .env.example to .env, configure your provider,")
        print("then run: set -a; source .env; set +a; python3 scripts/extraction_eval.py")
        return 2

    api = Api(args.api_url)
    try:
        api.login(username, password)
    except Exception as error:  # noqa: BLE001 - report any connection failure plainly
        print(f"error: cannot reach the API at {args.api_url} ({error}).")
        print("start it with your .env loaded: set -a; source .env; set +a; dotnet run --project apps/api")
        return 2

    expected = json.load(open(os.path.join(DATASET_DIR, "expected.json")))
    reports = []
    for file_name, expected_doc in expected.items():
        file_path = os.path.join(DATASET_DIR, file_name)
        document_id = api.upload_document(file_path)
        run = api.extract(document_id)
        candidates = [c for c in api.pending_candidates() if c["runId"] == run["id"]]
        report = score_document(expected_doc, candidates, run)
        report["file"] = file_name
        reports.append(report)

    print("\n=== Extraction evaluation (spec §39) ===")
    failed = False
    for report in reports:
        problems = (
            (not report["schemaValid"])
            or report["missingEntries"]
            or report["incorrectFields"]
            or report["hallucinatedEntries"]
        )
        failed = failed or problems or not report["schemaValid"]
        flag = "FAIL" if problems else "PASS"
        print(f"\n[{flag}] {report['file']} — accuracy {report['fieldAccuracy']:.0%}")
        print(f"  schema valid: {report['schemaValid']}, entries: {report['extractedEntries']}/{report['expectedEntries']}")
        for problem in report["incorrectFields"]:
            print(f"  incorrect: {problem}")
        if report["missingEntries"]:
            print(f"  missing entries: {report['missingEntries']}")
        for hallucination in report["hallucinatedEntries"]:
            print(f"  hallucinated: {hallucination}")

    overall = sum(r["fieldAccuracy"] for r in reports) / len(reports) if reports else 0
    print(f"\nOverall field accuracy: {overall:.0%} over {len(reports)} documents")
    if failed and not args.lenient:
        print("FAIL: extraction did not match the expected dataset (run with --lenient to downgrade).")
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
