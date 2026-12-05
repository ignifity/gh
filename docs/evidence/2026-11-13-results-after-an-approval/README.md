# Results that reach a card after its approval (13 November 2026)

Essential outcome 6 asks that the measures of an organization are evaluated and reassessed, and outcome 2A that systems exchange governance information. Since 12 November a system can send its measured results through the results door, and the hub attaches the file to the card of the system. What was not shown: results that arrive after the card was approved. The approval of a person is bound to the files the card had, so new numbers must be found by the next check of the register. Qussai said yes to this proof on 13 November at 08:18.

| When (Ottawa) | What was done | By | Where the proof is |
|---|---|---|---|
| 08:35 | A first delivery for card 3 was refused by the door: the request said what produced the numbers in 207 characters, and a results file allows 200. Nothing was kept or attached | Pull request 271 | Workflow run 43434977489, file 1 |
| 08:43 | The delivery with that line in 196 characters. The hub attached `door-2026-11-12-1a4fc47066cc.measures.json`, 399 bytes, to card 3. The card was approved at revision 30 and stayed in Approved | Pull request 272 | Workflow run 43436201813, record `run-d30eaad266b359e0`, file 2 |
| 08:48 | A flag at the pinned snapshot, locked to card 3. Its preview read eleven systems and named card 3 with files changed, 1 added. The flag sent card 3 back to New and nothing else | Pull request 273 | Workflow run 43436940242, records `run-1ddfed371e0c766f` and `run-b9e0a031e42fd9c5`, file 3 |
| 12:21 and 12:26 | The owner sent card 3 again, and approved the new assessment. It holds the measures against the newest result of each on the card. The read at 13:30 shows it | Qussai on the board. Pull request 283 | Workflow run 43483124951, record `run-2831c92dbcb10d72`, file 4 |

What the files show:

* File 1: the knock without a key is refused with 401. Then the answer of the door to the delivery, 400, with the reason in the words of the reader of the hub. The script stops there. The mistake was in the request, and the door was right. The script of the pipeline now holds a file against `MeasuresFile` of the published interface before it sends, so such a request stops at its pull request.
* File 2: the knock, the name the door gave the file and the hash of what it took, the record of the delivery, which is what the published interface says, and the line that the hub attached the file. The name and the size are the ones the log held before the run.
* File 3: the preview with one block for each of the eleven cards, and the flag with the same blocks. For card 3 both say that the files attached to the card were changed after the approved run, 1 added, and that the approval was bound to the files as they were. The last line of the flag says which card was sent back.
* File 4: the new assessment of card 3, approved. Wrong findings: 10.6 percent on a sample of 432, measured on 12 November, against at most 15, from the file of this delivery, with the words that the last approved assessment had 10.1 percent and that the value moved by 0.5. Instruments left out: 0 runs on a sample of 12, from the same file. The difference between two batches: 1.7 points, from the file of 11 November. All three are met. The line "decision" names who approved, when, and the approval hash. The assessment was made against the snapshot that held a seventh document that day (`docs/evidence/2026-11-13-a-framework-that-is-retired`): the card does not name that document.

What the files do not show, and what is not claimed:

* The comment the hub wrote on card 3 when it sent the card back. It is on the board and not in a log of the pipeline.
* The third measure of Gatehouse, the difference between two batches of the same inputs, was not measured again. It is not in the file of this delivery, and the hub takes it from the file of 11 November.
* The numbers of the delivery rest on expected findings that are a draft no person approved.
* The key of the results door lets its holder send results for any system. This is said in `interfaces/README.md`, and it is not changed by this proof.
