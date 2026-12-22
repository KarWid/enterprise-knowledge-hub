# TODO

- [x] Protect document diagnostics with `DocumentDiagnostics:Enabled` and the `Documents.Diagnostics` policy. All four document query handlers use the shared access service. Diagnostics require an authenticated `OrganizationOwner` in the validated current Organization; other readable roles receive basic document responses and cannot access text/chunk previews. Extraction and chunking continue independently of diagnostics access.

- [x] Hide document preview actions when diagnostics access is denied. The action menu uses the optional chunking metadata as the current full diagnostics view marker. Content preview additionally requires completed extraction; chunk preview requires completed chunking. Backend policy checks remain authoritative.

- [ ] Report embedding token usage per Organization. Sum Azure-reported input
  tokens once per provider request, including retries that report usage.
  Deduplicate repeated writes for the same request ID and show attempts with
  missing usage as unknown. Each retry can consume a new local rate-limit
  reservation. Keep those token estimates separate from reported usage, and
  use Azure Cost Management for billed costs.
  [Document embedding token statistics](DocumentEmbeddings.md#token-statistics)

- [x] Use policy results from `/api/me` to control navigation, direct route
  access, and actions for the selected Organization. API endpoints enforce
  their own policies on each request.

- [ ] Optional extension for configurable permissions. If Organizations need
  custom role permissions or individual grants, persist them against roles or
  memberships, migrate existing role access, and use the stored grants as
  inputs to the existing authorization policies.

- [ ] Configure production invitation email delivery. Add a real
  `IEmailProvider`, set `InvitationEmail:WebOrigin` to the public web origin, configure the sender,
  and verify delivery to external recipients. Development uses
  `InvitationEmail:SimulationEnabled` and shows an owner-only test link.
  To verify both join flows, open the test link in a separate browser session
  and sign in as the intended recipient. Resend earlier pending invitations
  to issue a link with a current token.

- [ ] Add a reusable loading indicator for `ChatsPage` while the selected
  Organization is being resolved. Use a dedicated loading state so the page
  can render `OrganizationChats` once an Organization is available.

- [ ] Stream chat answers so the UI can display text as it is generated.
  Evaluate streaming over HTTP with Server-Sent Events and how to finalize
  the saved conversation turn with verified citations.

- [ ] Put Azure OpenAI behind a private endpoint for production. Connect App Service to the virtual network for outbound traffic and link the `privatelink.openai.azure.com` private DNS zone so the existing OpenAI hostname resolves privately. Verify that the API can generate embeddings over the private connection using its managed identity, then disable public network access on the OpenAI account. [Azure OpenAI private networking](https://learn.microsoft.com/en-us/azure/ai-services/cognitive-services-virtual-networks)

  **Video talking point** — “The demo API calls Azure OpenAI over its public endpoint and authenticates with its managed identity. In production, I’d route that same call over a private Azure network and turn off public access to the OpenAI account.”
