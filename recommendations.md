# Accord recommendations

These are simulated task reviews, not interviews. Each pass uses Chromium,
the development persona picker and fictional records in an isolated database.
The [tracker](improvement-tracker.md) links the work to local commits.

## Initial recommendations: incident handoff

- [x] **Show active incidents on My services.** System Admin needs a current
  handoff, not another maintenance list. Incident Admin needs a direct link to
  publish the next update. Service Desk needs the newest note, not the first
  one. IT Analyst and Federated Partner need the visible impact count without
  implying that they can manage the incident. Show at most five active
  unplanned incidents, newest activity first, with a route to the rest.
- [x] **Find gaps in owner contact coverage.** Service Desk and Incident Admin
  need to spot missing escalation contacts. System Admin and IT Analyst need
  a path to correct them; partners should be able to check their own records.
  Filter readable results by missing usable owner email, alongside search.
  Restricted fields are unknown, not evidence that a contact is missing.
  This is not a test of SMTP delivery or partner group membership.

**Verified:** All five roles saw the second note rather than the first, opened
the linked incident and saw the correct update permissions. Filtering removed
the public service with a contact and retained the internal service without one.

## Persona passes

### 01 — Follow an incident from triage

- [x] The related incident sent all five sessions to `/`, with no incident
  details. Service Desk lost the caller's context; Incident Admin and System
  Admin lost the update form; IT Analyst and Partner lost the impact list.
  Opened the authorized detail route instead. All five reached the right
  title and only the two managers of incidents saw the update form. The
  owned-services shortcut also stayed on the dashboard.

### 02 — Stay on the inventory record

- [x] Following Outages on the affected record returned every role to Home.
  Desk and Incident Admin need the incident list, Partner needs dependencies,
  and Admin and Analyst need a reliable way back into a collapsed editor.
  Section links now retain the page. Five roles reached Outages and expanded
  Dependencies; both managers reopened Edit after manually closing it.

### 03 — Find an outage by the service a caller names

- [x] Searching by the downstream application's full name returned zero
  incidents in all five sessions. Desk and Partner know the symptom, Analyst
  needs propagated impact, and Admin and Incident Admin need to separate
  maintenance from interruptions. Match visible affected names as well as
  titles. All roles found both names, excluded planned work, returned to
  their search and cleared the filters.

### 04 — Separate direct from downstream impact

- [x] The incident detail showed one combined list and no component search
  in any role. Incident Admin and Admin need the direct set before a correction,
  Analyst needs downstream scope, and Desk and Partner need a fast name check.
  Verified one direct and one propagated service, including no matches for a
  conflicting name, in all five sessions. Filtering never mutates impact.

### 05 — Put disrupted components first

- [x] All roles sorted inventory by Status and saw an operational service
  above two outages. Admin and Analyst need a combined worklist; Desk,
  Incident Admin and Partner should reach the history without opening the
  editor. All five now saw the outage first, filtered to the two affected
  services and followed the readable badge to recorded history.

### 06 — Distinguish my work from campaign progress

- [x] Admin and Analyst saw three pending records but could answer none;
  Partner saw two actionable records. Desk and Incident Admin saw “No
  campaigns yet” despite an active campaign. Distinguish unassigned from
  nonexistent. Both managers searched pending work without response rights,
  Partner submitted a change request and saw one remaining assignment;
  the two unassigned sessions saw no campaign names. Filters lock while editing.

### 07 — Surface requested changes, not just completion

- [x] After Partner requested an update, Analyst saw only “1 / 3 reviewed”.
  Both managers need to distinguish confirmations from requested changes.
  Partner needs to find submitted suggestions again; unassigned Desk and
  Incident Admin must not infer totals. Scoped counts now link to responses.
  Partner and Analyst reached the one recommendation; zero counts had no link.
  Separate campaign tests covered confirmation exclusion and retirement inclusion.

### 08 — Explain why a neighbor matters

- [x] All five saw only the downstream name and “Outage”. Analyst and
  Partner need to check the dependency strength. Incident Admin and Desk need
  to isolate disruption, and Admin needs to distinguish hidden metadata from
  a hard connection. All five traversed a hard connection with the affected
  filter enabled. Map tests covered soft links, restricted details, healthy
  neighbors, clear and the full directional trace.

### 09 — Preserve the investigation across views

- [x] All five opened the downstream record and found no link back to its
  neighborhood. Admin and Analyst could trace a direction but not resume at
  that node. Desk, Incident Admin and Partner need a precise handoff from
  status or triage. All five reopened the exact downstream service, moved
  upstream and kept that focus after refresh. An unavailable ID showed no
  substitute service and offered a way back.

### 10 — Make layered cards usable without a mouse

- [x] Each persona selected the downstream service in Layered flow and found
  zero interactive diagram nodes. Admin and Analyst need to follow an edge;
  Incident Admin and Desk need legible health and a quick jump to the affected
  service. Partner needs the same keyboard route without new access.
  Visible cards now open the focused explorer. All five measured a 25% width
  increase and reset. Desk used a pointer; the other four used Enter. The
  integrated browser suite also passed hover, list and automated accessibility
  checks. These checks do not replace human assistive-technology testing.

## Inventory and map review

- [x] **Spot disruption before paging.** Desk and Incident Admin need a count
  across pages; Admin and Analyst need to keep other filters; Partner must
  see only authorized totals. Reuse the explorer's health shortcuts.
- [x] **Go straight to the map.** Desk and Incident Admin need to trace an
  impacted service, Partner needs the right neighborhood, and both inventory
  managers need to check connections without opening an editor. Use a compact
  link beside status, not another wide action column.

All five sessions initially had zero health shortcuts and zero map links in
results. Retest: Outage showed two, kept the search narrowed to one, and
keyboard activation opened the exact downstream neighborhood.

- [x] **01 — Work queues.** The five roles could only scan rows for review
  labels or missing owners. Admin and Analyst can now isolate pending changes,
  Partner can check submissions, and Desk and Incident Admin can find gaps
  in escalation coverage. The two disrupted services separated correctly
  into one pending and one unassigned result. Hidden owners are not gaps.

- [x] **02 — Combined lookup.** All five got zero matches for `public faculty`.
  Desk and Incident Admin can combine service and unit, Partner can search
  by owner, and Admin and Analyst can narrow repeated names. All terms must
  match visible fields of one row. Mixed case, spacing, reversed owner/name
  order and a conflicting owner passed.

- [x] **03 — Resume a queue.** All five retained the faculty filter but
  returned from page two to page one. Admin, Analyst and Partner lost their
  review position; Desk and Incident Admin had to find the next service
  again. Record-to-list navigation now retains the page within Inventory,
  clamped to fresh results. All returned to page two and a new query reset
  to page one. No search or owner data is stored in the URL.

- [x] **04 — Direct diagram.** No persona had zoom buttons on a record.
  Desk and Partner need keyboard controls, Incident Admin needs a quick
  reset, and Admin and Analyst need space to inspect links. Moved the two
  explanatory paragraphs into a legend and shared the map controls. All
  five reduced the actual diagram scale with Enter and restored it with Fit.

- [x] **05 — Record dependency search.** Each role had three providers and
  no list search. Desk and Incident Admin need the opposite endpoint, not
  the current record. Partner and inventory managers need drafts and zoom
  protected. Filtering is disabled during relationship edits. All five
  narrowed three providers to one, excluded the current name, cleared the
  filter and retained the reduced diagram scale.

- [x] **06 — Search within a neighborhood.** Three providers, but no local
  search: the global picker changes the central component. Desk and Partner
  can now locate a neighbor without losing context, Incident Admin can
  combine it with affected-only, and both managers can follow the match.
  All five verified an empty intersection, stable center and cleared local
  search after moving to the provider.

- [x] **07 — Direct reach.** The outage with one consumer always ranked
  above a healthy provider with two. Keep health first for Desk and Incident
  Admin. Give Admin and Analyst a reach sort and Partner alphabetical lookup.
  All five verified both orders without moving the center. Counts describe
  visible, approved direct connections, not total incident impact.

- [x] **08 — Change map scope.** After moving to a provider, all five
  sessions saw no selected node on the full map. Admin and Analyst need to
  locate it in context; Desk, Partner and Incident Admin need the return trip.
  The selection now sits above the long tables. All five verified the graph
  selection and returned to the newly keyboard-selected service, not the
  original deep link. Paged scopes still load independently.

- [x] **09 — Orient a trace.** Name, kind and status alone did not show
  distance. Desk and Partner need the starting point; Incident Admin needs
  direct impact; Admin and Analyst need indirect paths and a direction switch.
  All five traced three direct and one two-hop provider, hid the indirect
  provider, reversed direction and returned to all five rows. Distances use
  the shortest visible approved path, not latency or outage severity.

- [x] **10 — Keep search context.** All five saw zero relationships when
  searching for one provider. Desk and Incident Admin can now include its
  immediate neighbors; Partner gets a distinct label for nonmatches. Admin
  and Analyst can check the same link on the diagram and in the table.
  The five-role test retained exactly one adjacent service, excluding a
  second hop and a sibling outside the trace. Direct-only, reset and 320px
  reflow passed. Proposed links do not add neighbors.
