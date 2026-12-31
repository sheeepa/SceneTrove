# Preflight and simulation

> Simulation writes local trial records only. It cannot establish that an editor imported the assets.

## Project preflight and simulation

1. In a test library, select objects and open More → Project delivery and history → Offline review or simulation. Create a simulated UE or Blender target. Specify its version, name and relative destination. Native UE content keeps its mount. Versions and plug-ins are simulation assumptions. Actual host support needs separate verification.
2. Check planned additions, exact matches and blockers. Select a row to see its mapping, dependencies, slots and dimensions. Expand the offline JSON for details. Default preset warnings are separate from required checks. Verify actual usage and copying rights before proceeding.
3. Reopen the menu, select a target by ID and choose Review and simulate delivery. Optionally include whole source groups. Review up to 128 objects and 2,048 files. Reuse requires a matching target, revision, usage terms, dependencies and preset. Conflicts are preserved. Only simulated app records change. This does not start a host, create a scene object or write project files.
4. More → Simulation history can reconnect a specific target. Reconcile pending results using the original operation ID. Avoid resending them. Undo reviews only newly created, unmodified objects without later references. A return list checks known revisions and dependencies. Simulated objects never establish real host usage.
5. Ordinary export or dragging out provides files. The receiving software controls any import, linking, saving and reopening. Simulation never starts a host. The Blender file workflow is described separately.

## Controls and actions

| Feature | What you can do | Where to start |
| :--- | :--- | :--- |
| **Project preflight** | Set a simulated target, version, folder and mounts. Check dependencies, rights, conflicts and default rules. Review proposed additions, reuse, blockers and plan JSON. | Project delivery › Offline review |
| **Simulation** · Simulation | Rehearse delivery, examine history, reconcile by operation and preview withdrawal and return sets. Writes simulation records only. | Simulation history |
| **Targeted transfers** · Plug-in | Prepare an archive or verify a project directory and connection code. Send a reviewed file list, reconcile after disconnects and confirm import in the host. | Send to connected project |
| **Reopen receipts** · Plug-in | Reopen the saved project, validate receipts for the original operation and record additions, reuse and usage history. Reconcile interrupted steps by operation ID. | Project delivery › Reopen receipts |
