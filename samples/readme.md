# LabAlert Sample HL7 Messages

These sample HL7 v2 `ORU^R01` messages and MLLP sender script demonstrate how LabAlert classifies, stores, and displays **Critical**, **Abnormal** (non-critical flagged), and **Normal** lab results.

## Sample Files

| File | Patient / Unit | OBX Rules Demonstrated | Stored in DB (`dbo.LabResults`) | Shown in UI |
| --- | --- | --- | --- | --- |
| [`01-normal-results.hl7`](01-normal-results.hl7) | `P1001` (`Elena Carter`, `MED_CLINIC`) | `GLU` (`92`, range `70-100`, flag `N`) and `NA` (`135`, inclusive range `135-145`, no flag) | Yes (`Severity = 'Normal'`) | **No** — normal results are filtered out of `/api/results` |
| [`02-abnormal-noncritical.hl7`](02-abnormal-noncritical.hl7) | `P2002` (`Marcus Miller`, `STEP_DOWN_2`) | `WBC` (`14.8`, flag `H`) and `HGB` (`11.2`, range `12.0-16.0`, flag `N` but out of range) | Yes (`Severity = 'Abnormal'`) | **Yes** — shown with priority `Abnormal` below `Critical` rows |
| [`03-critical-results.hl7`](03-critical-results.hl7) | `P3003` (`Linh Nguyen`, `ICU_4B`) | Critical flags `HH` (`K` `6.9`), `PANIC` (`TROP` `2.40`), and `LL` (`GLU` `34`) | Yes (`Severity = 'Critical'`) | **Yes** — sorted at the **top** of the UI with priority `Critical` |
| [`04-mixed-severities.hl7`](04-mixed-severities.hl7) | `P4004` (`Jordan Davis`, `ED_BAY_3`) | Single order containing `Normal` (`NA` `140`), `Abnormal` (`CREAT` `1.9` `H`), and `Critical` (`LAC` `5.6` `AA`) | Yes (all 3 rows in one transaction) | **Yes** — only `LAC` (`Critical`, sorted first) and `CREAT` (`Abnormal`) appear |

## How to Run

1. Start the LabAlert server with `ConnectionStrings__LabAlert` configured and `schema.sql` applied (see [`../server/readme.md`](../server/readme.md)).
2. Start the LabAlert client (`npm run dev` in `client/`, see [`../client/readme.md`](../client/readme.md)) and open it in your browser.
3. From the repository root, send all sample messages over MLLP (`127.0.0.1:2575` by default):

   ```sh
   node samples/send-hl7.mjs
   ```

   You can also send a single file or target a custom host/port:

   ```sh
   node samples/send-hl7.mjs samples/03-critical-results.hl7
   node samples/send-hl7.mjs --host 127.0.0.1 --port 2575 samples/02-abnormal-noncritical.hl7 samples/03-critical-results.hl7
   ```

4. Refresh the LabAlert web UI:
   - All `Critical` results (`HH`, `PANIC`, `LL`, `AA`) appear at the **top** of the table regardless of arrival order.
   - `Abnormal` results appear below `Critical` results.
   - `Normal` results (`01-normal-results.hl7` and `NA` from `04-mixed-severities.hl7`) are persisted in `dbo.LabResults` but do not appear in the unacknowledged alert queue.
   - Clicking **Acknowledge** on any row sets `AcknowledgedAt` in SQL Server and removes it from the UI.

> **Note:** If the server replies with `MSA|AE|...` instead of `MSA|AA|...`, check the server logs—typically `ConnectionStrings__LabAlert` is missing or `dbo.LabResults` has not been created yet.
