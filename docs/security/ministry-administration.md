# Ministry administration security boundary

Ministry administration is authority-scoped and does not replace national registry governance.

- Every portal request resolves an active, date-valid, non-merged ministry before opening a transaction.
- The API sets `neg.ministry_id` transaction-locally before reading `MinistryMemberships`; PostgreSQL FORCE ROW LEVEL SECURITY remains enabled.
- Only an active `MinistryAdministrator` may read the membership roster or update non-administrator memberships. Any active ministry member may read the ministry's institution registry list.
- A ministry administrator may assign only `MinistryViewer` or `MinistryDataSteward`. Granting `MinistryAdministrator`, changing another administrator, or changing their own membership is rejected; national provisioning remains the trusted path for administrator grants.
- Membership revocation is terminal. A suspended membership may be reactivated; pending membership transitions remain under national provisioning.
- Membership changes run in a serializable transaction and emit a `RegistryAuditEvent` containing the actor, record, operation, previous/new role and status, reason, correlation identifier, and timestamp.
- Ministry staff can view institutions registered under their authority. Changing an institution's ministry authority remains a national registry operation and is deliberately unavailable to ministry administrators.

The API limits membership results to 200 and institution results to 500 per request. A future paginated registry query can extend these limits without changing the authorization boundary.
