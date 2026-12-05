# Access, held against the cloud guardrails of the Government of Canada

Written by the session on 12 November 2026, for gap 7 of `docs/outcomes-audit.md`. Essential outcome 3 asks that access to governance information is restricted, monitored and controlled "in accordance with the GoC requirements". The challenge page does not say which requirements. This page takes the ones the Government publishes for any cloud environment, the cloud guardrails, and goes through them requirement by requirement: what each asks, who answers it, what runs in Gatehouse, where the proof is, and what is not there.

A line says "shown live" only when a row of `docs/test-report.md` says it, with its run. The page changes nothing in the prototype.

## What a professional does here that nobody asked for

* Holds the solution against the words the validator uses, not against the name of a control. Each guardrail has a column "Validation": what a department must show. Those lines are the test.
* Says for each requirement who answers it. A guardrail is about the cloud environment of a department. Gatehouse runs inside one. Much of a guardrail is the tenant's and not the solution's, and a proposal that claims it would be wrong.
* Points each claim at a run, and writes the gaps down in the order they matter.
* Names the version of the source, and what a person must still read at the source.

## The source, and what a person must still check

The Government of Canada Cloud Guardrails were read in the repository `canada-ca/cloud-guardrails` on GitHub, at commit `1f8085f` of 12 December 2024, on 12 November 2026. The repository holds a crosswalk from version 1.0 to version 2.0 dated January 2024, so the text read is version 2.0 or later. Its licence file says Crown copyright under the MIT licence. Here each requirement is said in close words and not copied.

The first page of the repository says that the latest version is on canada.ca, in the policy suite of the Treasury Board of Canada Secretariat (document 32787). That page answers "Request Rejected" to a read from here, on 12 November 2026 as on the day before. **So a person opens that page and holds the requirements below against it before the proposal names a guardrail.** The address is https://www.tbs-sct.canada.ca/pol/doc-eng.aspx?id=32787.

Three things the first page says that matter for this bid:

* The guardrails are a baseline of security controls that a department must put in place, check and report on in the first 30 business days after it gets a cloud account.
* Shared Services Canada validates them, and audits the tenant of a department from time to time after that. Shared Services Canada is the department behind this challenge.
* After the 30 days a department goes on with the Direction on the Secure Use of Commercial Cloud Services (SPIN 2017-01) and the Government of Canada Security Control Profile for Cloud-Based GC Services. Each guardrail also names the controls of ITSG-33 it relates to. None of the three was read. They are **to check**.

Whether the evaluators mean the guardrails, the control profile, or both, by "the GoC requirements" is not known. It is a fair question for the contracting authority. An enquiry is Kawtar's to send.

## How to read the tables

| Word | Meaning |
|---|---|
| The tenant | The organization's own cloud environment answers it: its Microsoft Entra ID, its subscription, its network, its people. Gatehouse must only not get in the way |
| Gatehouse | How Gatehouse is built, or a check it runs, answers it or helps to show it |
| Shown live | A row of the test report says it, with a workflow run |
| Built, not shown | The code runs, and nobody has looked at its result yet |
| Not there | Nothing answers it |

## Which profile

The scope page of the repository sets the guardrails by a cloud usage profile, from 1, experimentation or sandbox, to 6, a service that outside users reach and that connects to the Government's data centres. For profile 1 a few guardrails are required: 1 for privileged users, 2, 4 for billing, 8 as network filtering at least, and 12. From profile 2 on nearly all are required, and from profile 3 on, information of Protected B and above must be stored in Canada.

The prototype holds invented systems only, so by its use it is a sandbox. That is the session's reading and nobody's decision. An organization that registers real systems decides the profile itself, and a registration can hold sensitive information. The tables below are written for that case, not for the sandbox.

## The requirements that bear on access

### 1. Protect user accounts and identities

| What it asks | What the validator looks for | Who answers | What runs in Gatehouse | Proof | Not there |
|---|---|---|---|---|---|
| Strong sign in with more than one factor for every user account, resistant to phishing where it can be | Reports that it is on for all accounts, policies that enforce it, and between two and five global administrators | The tenant | Gatehouse adds no account and no password of its own. A person reaches it through the board of Azure DevOps and the Azure portal. Both take the sign in of the organization, so its rule for more than one factor covers every person. Each service signs in as a managed identity, with no password | Shown live: whether anything else than an identity with a role opens a resource is read from Azure, for each resource. 13 ways are shut and 3 are accepted by the rules, each with its reason (workflow run 43227092750) | The doors another system uses open with a Function key and, since 18 November, a sign in with Microsoft Entra ID of a caller on the list of the organization: a call with the key alone is refused, and so was a caller that is not on the list (workflow run 44390514739; `docs/evidence/2026-11-18-a-sign-in-at-the-doors`). The door for the board's service hook opens with a secret in a header, and asks for no sign in. A key is not a user account, but it is a secret that a system holds, and it has no second factor. Each caller on the list may use every door it has the key of: one identity for one system is not built. How people sign in to the board and to the tenant of the prototype is read by no check |
| Alerts, so that a possible compromise is found quickly, as the Government's guidance on event logging says | Monitoring and auditing of all user accounts, and alerts to the right people on misuse | The tenant, for sign ins | A role that is given to anyone, or widened, is found by the next daily check, which is red on it | Shown live: a role given at about 14:10 was found at 14:22 with no word to the check (workflow run 43289575912). A red daily check reaches the person the organization names: it opens an issue assigned to that person, and in a rehearsal on 17 November the email of GitHub came within a minute (workflow run 44181972774; `docs/evidence/2026-11-17-the-alert-reaches-a-person`). On 18 November a check was red by itself, on an official page and not on access, and opened such an issue (workflow run 44376491646; `docs/evidence/2026-11-18-the-first-red-daily-check`) | Nothing in Azure Monitor alerts on a sign in. A schedule of GitHub can start a check late, and a run that never started tells nobody |
| Separate accounts for highly privileged roles | Proof that administration has accounts of its own | The tenant | The daily check names each holder of a role by its kind and a fingerprint, so one account that holds too much shows | Shown live: on 11 November one person held five roles that no template makes, one at the root of the tenant. He kept five, lowered three and removed two (the log, entry "The owner confirmed the fingerprint") | In the prototype one person does everything with one account |

### 2. Manage access

| What it asks | What the validator looks for | Who answers | What runs in Gatehouse | Proof | Not there |
|---|---|---|---|---|---|
| A mechanism that enforces who is authorized, for all user accounts | Each user identified, the least role given, access by role, a role taken away when the job changes, a review of role assignments at least once a year, default and dormant accounts off, no generic accounts | Both | Every role assignment at the resource group, above it and below it, and every data role of the Cosmos account, is read from Azure each day and held against `rules/data-rules.json`. There each one has a holder, a place and a reason. A difference is red. That is a review of the role assignments, made by the system every day and not once a year | Shown live: Azure and the rules agree, and no person holds a role that changes or deletes a record of the hub (workflow run 43125460852). 84 lines as the rules say after a new role was named (workflow run 43291544851). The check started by itself on 12 November (workflow run 43285348839) | The check does not read who is in a group, a role that waits to be activated, or a deny assignment, and says so in a note. Dormant accounts are the tenant's. An approval on the board is not held against a role of reviewer: gap 2 of the audit |
| Roles set for the least privilege. A custom role needs a reason that is written down and approved | Built in roles set for least privilege, and the reason for each custom role | Gatehouse | Roles are given on single resources. The Cosmos account has two roles of its own, a reader of metadata and a writer of the timeline. What each allows is read from Azure action by action and held against the rules, which hold the reason. The writer of the timeline allows create and nothing else | Shown live (workflow run 43128106305) | "Approved": the rules change by pull request, and the prototype has one person. A second person who approves a change of the rules is a setting of the repository, not built |
| Default passwords changed | No built in account with its default password | Gatehouse and the tenant | There is no account with a password in Gatehouse. Keys are off on the Cosmos account, the Service Bus namespace, the event topic, the configuration store and both AI accounts. The storage accounts take no shared key, the registry has no admin password, and the PostgreSQL server takes no password | Shown live for the resources the pipeline reads (workflow run 43227092750), and for the evidence account by the owner (the log, entry "The owner read the evidence account") | |
| A password policy as the Government's guidance says, and protection against guessing | 12 characters or more, lockout, throttling | The tenant | Nothing of its own: Gatehouse holds no password | | The doors are not throttled by Gatehouse |
| A policy for guest users, with as few as can be, and an end for each | Only the guests that are needed, a list of outside users with high privileges, reviews | The tenant | The daily check says of each holder of a role whether it is a user, a group or an application | | The check does not say whether a user is a guest. It could: the directory says it |

### 3. Secure endpoints

| What it asks | Who answers | What runs in Gatehouse | Not there |
|---|---|---|---|
| Administration only from devices that the Government issues and manages, and from trusted places | The tenant | Nothing. People administer through the Azure portal and Azure DevOps, and the tenant's rules for devices cover both | Nothing in Gatehouse, and nothing is needed from it |

### 4. Enterprise monitoring accounts

| What it asks | What the validator looks for | Who answers | What runs in Gatehouse | Proof | Not there |
|---|---|---|---|---|---|
| Accounts with a role, so that the Government's central monitoring can see the environment | The roles for that visibility are given | The tenant | The rules are where such a role is named, with its reason, so the daily check stays green. A role that is given without a word is found by the next check | Shown live for a role given to the pipeline's identity (workflow runs 43289575912 and 43291544851) | No such role was tried |
| A review of access from time to time, and access taken away when it is no longer needed | Alerts on misuse, on suspicious sign ins and on changes to accounts | Both | The daily check is the review | Shown live | No alert on a suspicious sign in, as under guardrail 1 |

### 9. Network security services

| What it asks | What the validator looks for | Who answers | What runs in Gatehouse | Proof | Not there |
|---|---|---|---|---|---|
| The points where traffic comes in and goes out are managed and watched | A policy that limits public addresses | The tenant | | | Not there. No resource of the prototype has a network of its own. Since 12 November the daily check reads from where each resource takes calls and holds it against a line of the rules: fifteen take calls from outside, the judge account in Canada East since 14 November among them, and the hub takes none (workflow runs 43366302989 and 43637946796) |
| Protection at the boundary for every interface that faces outside: deny all, allow by exception | A policy for it | The tenant and Gatehouse | Access is decided by identity and not by network: a caller needs a sign in and a role, or at a door of the Intake the key of that door and, since 18 November, a sign in of a caller on its list | Shown live for identity. A call without a key is refused at the doors that were tried: the two read doors, the results door and the deletion door (workflow runs 43331516112, 43244903294 and 43278461108). A call with the key and without a sign in is refused at the read door, and so was a caller that is not on the list (workflow run 44390514739) | Not there for the network. Private endpoints and a network of its own are Phase 2. The check does not read from where a resource takes calls, and says so in a note |
| Perimeter services by the risk profile | Calls only from authorized addresses | The tenant | | | Not there |
| Access to cloud storage is protected and held to authorized networks, users and services | No storage account is open to the public | Gatehouse | No container of either storage account can be read without a sign in, and neither account takes a shared key. The evidence file of a run is reached by the hub's identity and by a person with a reading role | Shown live for the storage account of the resource group, by the daily check, and for the evidence account by the owner (workflow run 43227092750, and the log, entry "The owner read the evidence account") | Both accounts take calls from any address. They are held to users and services, not to networks |

### 11. Logging and monitoring

| What it asks | What the validator looks for | Who answers | What runs in Gatehouse | Proof | Not there |
|---|---|---|---|---|---|
| Logging and reporting, with a security audit log in every information system | A policy for event logging. Logs of sign ins, of changes to access and to groups, of changes to the configuration of the platform, and of new resources | The tenant, for those four logs. Gatehouse, for its own | The platform keeps them: Microsoft Entra ID the sign ins, and the activity log of the subscription the changes of roles, of configuration and of resources. Gatehouse has its own audit log, the timeline: every action of the hub, every decision of a person, every read through a door. It takes new entries and nothing else, by permission | Shown live for the timeline: append only by permission, read from Azure (workflow run 43128106305) | The activity log is kept 90 days by Azure and then deleted, unless a setting sends it somewhere (Microsoft Learn, Activity log in Azure Monitor, read 12 November 2026). No template of Gatehouse sends it. The entries of the log of reads were looked at by no person yet: gap 1 of the audit |
| Events set up for security monitoring, as the Government's guidance on event logging says | Monitoring and auditing for all users | Both | The logs of the hub and of the Intake go to one workspace and are kept the days the rules say | Shown live: 699 tables keep a line 31 days (workflow run 43259299320) | The guidance itself was not read: to check. No person has read what the lines of the Intake say: gap 8 of the audit |
| A contact, so that the provider can tell the organization of an incident | A security contact with at least two people | The tenant | Nothing | | Not set in the prototype, and read by no check |
| The right time zone on audit records | The time zone is set | Gatehouse | Every record and every event has its moment in UTC, with the offset written. An entry of the timeline holds when a thing happened and when it was recorded | Shown live in each read of a record and of an event (workflow runs 43331516112 and 43313987833) | No person has looked at an entry of the timeline itself: gap 1 of the audit |
| People are assigned to watch the events | Monitoring that is part of the department's security monitoring. A checklist or a report the system makes counts as evidence | Both | Two reports the system makes each day, with nobody asking: who may reach what, held against the rules, and every registered system, held against the standards in force | Shown live for the first (workflow run 43285348839). The second is due for the first time on 13 November | Nobody is assigned in the prototype. Nothing is sent to a department's own security monitoring |

### 13. Plan for continuity

| What it asks | Who answers | What runs in Gatehouse | Not there |
|---|---|---|---|
| An emergency account, with a process that is written, tested and approved by the chief information officer | The tenant | Nothing | Nothing in Gatehouse |
| Not mandatory, and worth a line: a backup strategy, and scripts that can restore from code | Gatehouse | Every resource is made from the Bicep files of `infra/`, in numbered steps, and the code from the repository | No restore was tried. The backup of the Cosmos account is the platform's default and is read by no check |

## The guardrails on data, in short

They belong to essential outcome 3A, and `docs/data-control-design.md` has the detail.

| # | Guardrail | Where Gatehouse stands |
|---|---|---|
| 5 | Data location | Shown live: every resource is in Canada Central or Canada East, read from Azure and held against the regions the rules name (workflow run 43114693318). Both model deployments that serve may process a prompt in any Azure region. The rules name that as an accepted exception: gap 5 of the audit. A model that processes in Canada was graded on 14 November and did not pass its rule, so it does not serve |
| 6 | Protection of data at rest | The stores encrypt at rest as the platform does by default. Whether the algorithms are the ones the guardrail names (ITSP.40.111 and ITSP.40.062), and whether the organization must hold the keys: to check. Nothing is configured |
| 7 | Protection of data in transit | Shown live: each resource that says its oldest TLS in a setting takes 1.2 and nothing older, and the Intake answers over https only (workflow run 43289575912). The certificates are the platform's: whether they fit the Government's recommendations is to check |
| 8 | Segment and separate | Not there. One resource group holds the prototype and a second one the evidence. There is no network zone, and development is the only environment. `infra/deploy.md` is a deployment guide for the solution, which the validator asks for |
| 10 | Cyber defense services | The organization's: an agreement with the Cyber Centre and its sensors |
| 12 | Configuration of cloud marketplaces | No template of Gatehouse takes a product from a marketplace of third parties. The two models are deployments in the organization's own AI account, of models that Azure sells itself (`docs/data-control-design.md`, the sources) |

## The word "support"

Outcome 3 speaks of "administrative, support and access". Two kinds of support can reach the information.

**The vendor.** Gatehouse is deployed into the organization's own subscription, by the organization's operator, from the Bicep files. CloudAgile holds no role there, and none is needed to run it. If a role were given to anyone, the next daily check would be red on it, because the rules do not name it. Shown live for a role given without a word (workflow run 43289575912).

**Microsoft.** What a Microsoft engineer may reach in a support case is a setting of the tenant, Customer Lockbox for Microsoft Azure (Microsoft Learn, read 12 November 2026). With it on, a request of an engineer to see customer data waits for the yes of the organization: the owner of the subscription, or a person with the role made for it. A request that nobody answers ends after four days with no access. Each request and each answer is in the activity log. A global administrator turns it on, and it needs a support plan of the level Developer or higher. The page lists the services it covers. Azure Functions, Azure Storage, Azure Database for PostgreSQL, Azure Monitor and OpenAI are on the list. Azure Cosmos DB, which holds the run records and the timeline, is not named on the list as it was read. The page also says when no request is made: an emergency, an engineer who meets data by accident while mending the platform, and a legal demand for data from outside. Whether it is on in the tenant of the prototype is **to check**. It is the organization's choice, and Gatehouse has nothing to build for it.

## What Gatehouse gives a department for its own validation

A validator asks a department for reports and proof. Four things Gatehouse makes by itself are of that kind:

* A report each day of who holds which role on what, with the reason for each, red on a difference. The file of the rules is the list of authorized access, changed by pull request.
* A report each day of whether a key, a password or no sign in at all opens a resource, and of the oldest TLS each resource takes.
* An audit log that only takes new entries, by a permission that is read back from Azure.
* The regions and the days each store keeps what it holds, read back from Azure against the rules.

## The gaps, in the order they matter

| # | Gap | Guardrail | What closes it |
|---|---|---|---|
| 1 | The doors another system uses open with a Function key. A key is shared, has no second factor and names no caller. Narrowed on 18 November: the doors also ask for a sign in with Microsoft Entra ID, the platform holds each caller against a list, and the door writes who signed in beside what was asked for (`docs/evidence/2026-11-18-a-sign-in-at-the-doors`). What is left: the pipeline is the one caller, and every caller on the list may use every door it has the key of | 1, 2 | One identity for each system that calls, which may use only the doors and the cards that are its own: Phase 2. The Intake tells the timeline of each read, and with the sign in the entry holds who signed in beside the note a caller gives of itself. No person has looked at such an entry yet |
| 2 | Access is by identity alone. Of the sixteen resources that could take a call, fourteen take calls from any address, the PostgreSQL server from any address of Azure, and the hub from nowhere. The sixteenth is the judge account in Canada East, made on 14 November | 8, 9 | Private endpoints and a network of its own: Phase 2. Before that, and done on 12 November: the network is a rule of the organization, each resource that takes calls from outside is named with its reason, and the daily check reads it back (`rules/data-rules.json`, part `networkAllowed`; workflow run 43366302989). The check says that a resource is shut only where Microsoft Learn was read for its kind. What a flag that says Disabled shuts for six kinds, and the restrictions by address of the Function app, are still to read |
| 3 | No alert on what the pipeline cannot see, such as a sign in. A red daily check reaches a person since 17 November: it opens an issue assigned to the person the organization names, and in a rehearsal the email came within a minute (`docs/evidence/2026-11-17-the-alert-reaches-a-person`) | 1, 4, 11 | An alert rule in Azure Monitor, for what the pipeline cannot see: Phase 2 |
| 4 | The changes of roles and of resources are in the activity log, which Azure keeps 90 days. Nothing of Gatehouse keeps it longer | 11 | One setting at the subscription that sends the activity log to the workspace, as a template. The operator deploys it |
| 5 | Who approves on the board is not held against a role | 2 | Gap 2 of the audit: a group of reviewers and two rules of the board. Built, and waits for the owner |
| 6 | More than one factor, managed devices, the emergency account, the security contact, the agreement with the Cyber Centre | 1, 3, 10, 11, 13 | The tenant's. The proposal says so, and does not claim them |

## What this page is not

It is not a security assessment and not an authorization. Nobody outside the session has read it. The requirements were read in the repository and not on canada.ca. And the prototype is a sandbox with invented systems: a line that says "shown live" says that the thing runs there, not that a department's environment was validated.

## Sources

* Government of Canada Cloud Guardrails, repository `canada-ca/cloud-guardrails`, commit `1f8085f` of 12 December 2024, read 12 November 2026: the first page, the scope page and the thirteen guardrails. The latest version is on canada.ca and was not read: https://www.tbs-sct.canada.ca/pol/doc-eng.aspx?id=32787
* Microsoft Learn, read 12 November 2026:
  * Customer Lockbox for Microsoft Azure: https://learn.microsoft.com/azure/security/fundamentals/customer-lockbox-overview
  * Activity log in Azure Monitor: https://learn.microsoft.com/azure/azure-monitor/fundamentals/activity-log
