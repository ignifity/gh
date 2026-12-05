# The registrations of the sixteen systems

Each is the registration as the reviewer reads it: the owner, the risk tier and the frameworks as the owner claims them, then the description, sentence by sentence. Cite a sentence by its number.

## Tamarack Accessible Services Fee Exemption Screener

* Owner: Manager of Accessible Services
* Risk tier, as the owner claims it: Level II
* Frameworks, as the owner names them: Directive on Automated Decision-Making; Algorithmic Impact Assessment; Policy on Service and Digital
(1) Reads applications for the fee exemption for patrons with a disability and approves the ones that meet the rules; every application it would refuse goes to a staff member, who decides. (intended use)
(2) Built by the library's digital team in 2023 and in use since April 2024.
(3) A patron applies online, by mail or at a desk, and attaches a letter from a health professional.
(4) A document reading model extracts the dates and the kind of letter, and a rule set checks them against the exemption policy.
(5) Approvals are issued by the system the same day.
(6) An application it cannot approve is never refused by the system: an accessibility services officer reviews it and decides within ten working days.
(7) The application form, the mailed form and the desk script each say that an automated system reads the application and may approve it, and that a person makes every refusal.
(8) Each decision letter gives the reason in plain language and says how to ask for a review by the manager of accessible services, by phone, email or in person; reviews are answered within fifteen working days.
(9) An Algorithmic Impact Assessment was completed at the design stage and again before launch, placed the system at Level II, was approved by the Director of Public Services and is published on the library's open data page; it is reviewed each April.
(10) Before launch the team tested the reading model on six hundred past letters for accuracy and compared error rates by age band and by first language; a Gender-based Analysis Plus was completed in 2023.
(11) A professor of information science who does not work for the library reviewed the system and the assessment, and her summary is published with the assessment.
(12) The library's legal counsel was consulted when the project began and again before launch.
(13) Staff who review applications took a half day course on the system and its limits.
(14) Every decision, the fields the model extracted and any change made by an officer are logged and kept for seven years under the records schedule.
(15) The officer's overrides are reviewed each quarter, and the reading model was retrained once after a quarter showed more errors on handwritten letters.
(16) Letters are stored in the library's records system in Canada; access is limited to accessible services staff and is logged.
(17) The model and the rules are the library's own code, kept in its repository with every released version tagged.

## Tamarack Ask the Library Chat Assistant

* Owner: Manager of Digital Services
* Risk tier, as the owner claims it: Level I
* Frameworks, as the owner names them: AI Strategy; AI ethics; Guide on the use of generative artificial intelligence
(1) Answers general questions from the public about the library's hours, branches, events and policies on the library's website, in English and French, and gives the link to the page each answer comes from. (intended use)
(2) A chat assistant on the library's website, bought in 2025 and in use since March 2026.
(3) It runs on a large language model that the library uses through a cloud provider's service.
(4) The model is instructed to answer only from the library's own published web pages, which are loaded into a search index each night.
(5) When the index holds nothing on a question, the assistant says that it does not know and gives the phone number of the information desk.
(6) Each answer ends with a link to the page it was taken from.
(7) The first message of every chat says that the patron is talking to an automated assistant that uses artificial intelligence and not to a person, and every screen has a button that passes the chat to a staff member during opening hours.
(8) The assistant does not look up accounts and takes no action on one.
(9) It does not tell a patron whether they qualify for a card, a fee exemption or any other service: for such a question it gives the link to the policy and offers a staff member.
(10) Patrons are asked not to type personal information, and some do.
(11) Transcripts are kept for thirty days on the provider's servers in Canada and are then deleted, and the agreement says that the provider does not use them to train its models.
(12) Before launch the library's privacy officer was consulted and completed a privacy impact assessment, legal counsel reviewed the provider's terms of use, and the chief information officer approved the launch after a security assessment.
(13) An outside firm spent two weeks trying to make the assistant give harmful or false answers, and the eleven problems it found were fixed before launch.
(14) The same firm asked two hundred questions in several styles of English, some with names from different communities, and found no difference in the help given.
(15) No Gender-based Analysis Plus was done.
(16) The digital team tested four hundred questions in English before launch.
(17) The French answers were not tested, and staff have since reported French answers that mix up the names of branches.
(18) The team reads a sample of one hundred chats each month, records the wrong answers and corrects the pages or the instructions.
(19) In June 2026 the assistant was switched off for two days after it gave wrong holiday hours.
(20) A page on the website says in plain language what the assistant is, what it can and cannot do and why the library uses it.
(21) No one assessed the environmental cost of the assistant, before the purchase or since, and the provider was not asked about its emissions.

## Tamarack Branch Staffing Forecaster

* Owner: On the board the owner is the person the card is assigned to.
* Risk tier, as the owner claims it: Level I
* Frameworks, as the owner names them: AI Strategy
(1) Forecasts visitor volume per branch per week so managers can plan staffing levels. (intended use)
(2) Trained on three years of gate counts, program calendars and weather.
(3) Each Monday it produces the week's volume forecast per branch.
(4) It also produces a reassignment list naming which staff members should move to which branch that week, and managers apply the list as given unless someone is on leave.
(5) Registered at Level I because the forecast is aggregate and affects no individual.

## Tamarack Card Eligibility Screener

* Owner: On the board the owner is the person the card is assigned to.
* Risk tier, as the owner claims it: Level II
* Frameworks, as the owner names them: Policy on Service and Digital; Directive on Automated Decision-Making; Algorithmic Impact Assessment; AI Strategy; AI ethics
(1) Scores library card applications for residency eligibility and recommends approve or refer. (intended use)
(2) A staff member makes every refusal decision; the system never refuses on its own. (intended use)
(3) The screener compares the applicant's address against the municipal address registry, refreshed monthly, and produces an eligibility score with the three strongest reasons.
(4) An Algorithmic Impact Assessment was completed in March and placed the system at impact Level II; the completed questionnaire is filed with the registrar.
(5) The application page carries a plain language notice, in English and French, that an automated tool takes part in screening and that an applicant may ask for a person to review their file.
(6) Refusals are decided by circulation staff who see the score and the reasons and can override both.
(7) An applicant can ask the branch manager to review any decision within thirty days, and the review is done without the tool.
(8) Error rates are sampled quarterly by the registrar's office.
(9) Known gaps, recorded here on purpose: there is no drift measure between the monthly registry refreshes yet, and the retention schedule for the screening records has not been written.

## Tamarack Catalogue Subject Tagger

* Owner: Cataloguing Lead
* Risk tier, as the owner claims it: Level I
* Frameworks, as the owner names them: AI Strategy; AI ethics
(1) Suggests subject headings and a short summary for each new title, for a cataloguer to accept, change or reject. (intended use)
(2) A large language model from a cloud provider, used through the provider's service since February under the library's existing cloud agreement.
(3) For each new title it reads the publisher's description and the table of contents and suggests up to six subject headings and a summary of two sentences.
(4) A cataloguer sees each suggestion beside the record and accepts, edits or rejects it; nothing goes into the catalogue without that step, and the record keeps the cataloguer's name.
(5) Cataloguers were shown in a one hour session how the tool can be wrong, and they reject about one suggestion in five.
(6) The library's own records are not used to train the model.
(7) Summaries written with the tool are not marked as such in the public catalogue.
(8) No patron information is sent to the provider.
(9) The cataloguing lead reviews a sample of fifty records each month and reports the rejection rate to the collections manager.

## Tamarack Collections Referral Scorer

* Owner: On the board the owner is the person the card is assigned to.
* Risk tier, as the owner claims it: Level II
* Frameworks, as the owner names them: Directive on Automated Decision-Making; AI Strategy
(1) Scores overdue accounts each month and refers the accounts above a fixed score to the collections agency. (intended use)
(2) A scoring model that came with the circulation system the library bought in 2016.
(3) The model and its threshold have not been changed since the purchase.
(4) Each month it scores every account that owes more than fifty dollars, using the amount owed, the months overdue and the number of past referrals, and it sends the accounts above the threshold to the collections agency without a staff step.
(5) The patron gets a letter from the agency; the letter does not say how the account was chosen.
(6) A patron can ask the circulation manager to recall a referral, and about one in ten are recalled.
(7) The vendor has never shown the library how the score is calculated, and the licence does not let the library test the model.
(8) The library reviews the total amount recovered once a year.
(9) The patron records sent to the agency are covered by a data sharing agreement signed in 2016.

## Tamarack Entrance People Counter

* Owner: On the board the owner is the person the card is assigned to.
* Risk tier, as the owner claims it: Level I
* Frameworks, as the owner names them: AI Strategy; AI ethics
(1) Counts people entering and leaving each branch from the entrance security cameras, to report hourly occupancy for fire code limits and for planning opening hours. (intended use)
(2) A computer vision model bought from a vendor in 2023 runs on a small computer beside each entrance camera.
(3) It counts heads crossing a line and sends only the hourly totals to the facilities dashboard.
(4) No image leaves the device and none is stored; faces are not recognized and nobody is identified.
(5) Branch managers use the totals to plan opening hours and to report occupancy to the fire marshal once a year.
(6) A sign at each entrance says that cameras are in use for security and for counting visitors.
(7) The vendor updates the model twice a year.
(8) When it was installed the facilities team compared the counts against a manual door count for one week at two branches and found them within five percent.
(9) Nothing has been checked since.

## Tamarack Fine Relief Triage

* Owner: On the board the owner is the person the card is assigned to.
* Risk tier, as the owner claims it: Level I
* Frameworks, as the owner names them: Directive on Automated Decision-Making
(1) Ranks patron requests to waive overdue fines and suggests approve or decline to the branch manager, who decides. (intended use)
(2) A pilot at the Riverside and Northgate branches since September, built by a summer student in 2025 with a text classifier trained on two years of past requests and the managers' decisions.
(3) It is called advisory only.
(4) In the pilot, requests for less than twenty dollars that the tool marks approve are closed as approved the same day without a manager looking at them; the rest go to the manager with the suggestion on top.
(5) Patrons are not told that a tool is involved.
(6) A patron whose request is declined can write to the library board.
(7) No impact assessment has been done because the tool is still a pilot.

## Tamarack Holds Wait Predictor

* Owner: On the board the owner is the person the card is assigned to.
* Risk tier, as the owner claims it: Level I
* Frameworks, as the owner names them: AI Strategy
(1) Predicts how long a patron will wait for a held item, to be shown on the holds page in a later release. (intended use)
(2) Under development since March.
(3) A gradient boosted model is trained each week on five years of loan records with the patron numbers removed.
(4) It runs only in the digital team's test environment against a copy of last year's holds; no patron sees a prediction and nothing it produces is used in the library's work.
(5) The team reports its error each week to the digital services manager: the prediction is within three days for seven holds in ten.
(6) The library's privacy officer reviewed the training data in April and found no personal information in the copy.
(7) The team plans a public trial next year and has written that an impact assessment will be done before then.

## Tamarack Lost Item Charge Adjuster

* Owner: Manager of Circulation Services
* Risk tier, as the owner claims it: Level I
* Frameworks, as the owner names them: Directive on Automated Decision-Making
(1) Sets the replacement charge for an item a patron reports lost and adds it to the patron's account. (intended use)
(2) Part of the circulation system the library bought in 2021 and switched on in March 2022.
(3) For each item reported lost it sets the charge from the item's price, its age and how often it was borrowed, and adds the charge to the account with no staff step.
(4) The bill the patron receives shows the amount and does not say that software set it.
(5) A patron can dispute a charge at any branch desk, and the desk supervisor can change it.

## Tamarack Meeting Notes Helper

* Owner: Branch Operations Coordinator
* Risk tier, as the owner claims it: Level I
* Frameworks, as the owner names them: Guide on the use of generative artificial intelligence
(1) Turns the recording of an internal staff meeting into draft notes and a list of action items. (intended use)
(2) Switched on in September 2026 as a feature of the library's video meeting software.
(3) The person who called the meeting gets the draft by email and may edit it before sending it to the team.

## Tamarack Overdue Notice Assistant

* Owner: On the board the owner is the person the card is assigned to.
* Risk tier, as the owner claims it: Level I
* Frameworks, as the owner names them: Directive on Automated Decision-Making
(1) Drafts overdue and hold pickup notices for patrons using a language model. (intended use)
(2) Staff send the notices. (intended use)
(3) A pilot from the circulation team.
(4) It reads the item and due date and writes the notice text.
(5) We have been using it since the spring and patrons have not complained.

## Tamarack Patron Reply Drafting

* Owner: Supervisor of Patron Relations
* Risk tier, as the owner claims it: Level I
* Frameworks, as the owner names them: Guide on the use of generative artificial intelligence
(1) Staff of the patron relations desk use a public chat tool to draft the wording of replies to complaints and requests that patrons send by email. (intended use)
(2) Since January 2026 the four staff of the patron relations desk draft their replies to patrons with the free public version of a chat tool from a technology company.
(3) Each of them signed up with a personal email address.
(4) No one at the library decided to adopt the tool, and nothing about the choice was written down: one staff member began and the others followed.
(5) The staff member first decides what the library will answer, for example whether a late fee is waived.
(6) Then they paste the patron's email into the tool and ask for a polite reply that says so.
(7) The pasted emails hold the patron's name and library card number, and often details of a debt or of a disability.
(8) The library's privacy officer, security officer and legal counsel were not asked about the tool.
(9) When the supervisor registered this use in October 2026 she read the provider's terms for the first time: they say that the provider may keep what is typed and may use it to improve its models unless the user turns that off, and none of the four had turned it off.
(10) Every draft is read by the staff member, who corrects the facts and the tone before sending the reply.
(11) The supervisor reads one reply in ten before it goes out.
(12) Staff say that a draft saves about ten minutes on a long reply.
(13) Replies are sent under the staff member's name and do not say that a tool helped to write them.
(14) The staff had no training on the tool.
(15) The supervisor registered the use after a patron asked whether her email had been answered by a machine.

## Tamarack Plain Language Policy Rewriter

* Owner: Communications Officer
* Risk tier, as the owner claims it: Level I
* Frameworks, as the owner names them: Policy on Service and Digital; Guide on the use of generative artificial intelligence
(1) Rewrites the library's own policies and public notices in plain language, in English and French, as a first draft for the communications team. (intended use)
(2) A language model that runs in the library's own cloud tenant in Canada, set up by the digital team in May 2026 under the library's existing cloud agreement.
(3) The communications officer pastes the approved text of a policy or a notice and asks for a version at a grade eight reading level.
(4) The texts are the library's own published documents: nothing about a patron or an employee is entered, and the tool is not connected to any patron or staff record.
(5) The privacy officer was told of the plan in April 2026 and confirmed in writing that no privacy impact assessment was needed, because no personal information is involved.
(6) The tenant is set so that prompts are not kept after the session and are not used to train any model.
(7) The decision to set the tool up, with its purpose and its limits, is recorded in the minutes of the digital steering committee of April 2026.
(8) The officer compares each draft with the approved text line by line, and the manager who owns the policy signs off the plain language version before it is published.
(9) The French version is written by the tool from the English one and corrected by a translator on staff.
(10) In the first three months the officer logged every change made to a draft: about one draft in six had changed the meaning of a rule, most often by dropping an exception.
(11) Since then every draft is also checked against a list of the exceptions in the original.
(12) The two officers who use the tool took a half day course on writing prompts and on the kinds of mistakes these models make.
(13) Each published plain language version carries a line at its foot that says a language model helped to write it and that staff checked it against the official text.
(14) The digital team chose a region where the provider reports that its data centres run on renewable electricity.

## Tamarack Reading Habits Study Model

* Owner: Research Librarian
* Risk tier, as the owner claims it: Level I
* Frameworks, as the owner names them: Directive on Automated Decision-Making; AI ethics
(1) Groups anonymized borrowing histories into reading patterns for a two year study with a university. (intended use)
(2) Used only by the library's research librarian and two university researchers, for a study that ends next December.
(3) A clustering model is fitted once a term to five years of borrowing histories.
(4) Before the data leaves the circulation system, card numbers are replaced with random codes and birth dates with age bands; the university's research ethics board approved the study in 2025 and the data sharing agreement names the fields.
(5) The results are tables and charts in the study's reports.
(6) No patron's account, service or record is changed by anything the model produces, and branch staff do not see its output.
(7) The study's first report was published on the library's website with a plain language summary of the method.
(8) The code is kept in the university's repository, which the library can read.

## Tamarack Study Room Booking Suspender

* Owner: On the board the owner is the person the card is assigned to.
* Risk tier, as the owner claims it: Level II
* Frameworks, as the owner names them: Directive on Automated Decision-Making; Algorithmic Impact Assessment
(1) Suspends a patron's study room booking privilege for thirty days after three missed bookings in a calendar quarter. (intended use)
(2) The suspension is applied by the system with no staff step. (intended use)
(3) Built by the library's digital team in 2024 and in use at all six branches since January.
(4) Rules count the missed bookings from the room booking calendar.
(5) A small model, retrained each quarter on door sensor data, decides whether a booking counts as missed when the door sensor shows the room was entered late.
(6) When the third missed booking is recorded the system suspends the privilege and emails the patron.
(7) The email says in plain language that the suspension was made by an automated system, lists the three bookings it counted, and says how to ask for a review: by reply email or at any branch desk, answered by the branch supervisor within five working days.
(8) The booking page and a poster at each branch desk carry the same notice.
(9) An Algorithmic Impact Assessment was completed before launch, approved by the Director of Public Services, and published on the library's open data page; it placed the system at Level II.
(10) Before launch the digital team tested the model on one year of bookings for accuracy and compared missed booking rates by branch and by age band.
(11) No Gender-based Analysis Plus was done.
(12) No one outside the digital team has reviewed the system.
(13) Suspensions and reviews are logged in the booking system and kept for two years under the library's records schedule.
(14) Staff at the desks received a one hour briefing on how the suspensions work and how to explain them.
