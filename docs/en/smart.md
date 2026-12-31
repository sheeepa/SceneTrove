# Image, text and deep search

> Smart search requires a [model](components.md) and a [compatible index](indexing.md). Coverage depends on permissions, indexed content and available evidence.

## Start a query

1. Open the desired pack or asset list and choose Smart.
2. Enter a description in English or Chinese, or select a local PNG/JPEG. Type a modifier first to combine text and image.
3. Set explicit dimensions, type and color separately. Exclusion descriptions rely on model judgment.
4. Inspect match evidence before expanding suggestions or requesting a deep review.

Drop one local PNG or JPEG up to 8 MiB into the search field. Other drops still open the collection review. Choose More → Paste reference image or press Ctrl+Shift+V to use a clipboard bitmap or a single image file. Keep the query text to combine image and text. These actions do not start deep review or add the reference to the catalog.

## Interpret results and empty searches

Use Smart or Deep for Chinese and English. Deep applies to one explicit search. The selector then returns to Smart. Refreshing does not request a second deep review. Use Back to Smart to restore a valid prior result for the same query. If the grant or index changed, search again. Text searches show confirmed titles equal to the query first. Select Show suggestions to inspect alternatives, related results and exclusions needing review. Switching the view reuses the same ranking. A title match only establishes text equality. Similar objects can have different subjects. Check actual dimensions, type and usage rights.

The model index uses the source preview and available independent camera views. A hit can show the view that contributed its score. Changing a personal cover does not make it an inference input. Rebuild older indexes when idle to add view information. Find similar omits the reference item and retains distinct items with similar images.

Choose a local PNG or JPEG for image search, up to 8 MiB and 2048 pixels per side. Enter a modifier before selecting an image for a combined search. Find similar starts from the selected item. Visual evidence does not prove identity or usage rights. AI proposals can be accepted, rejected or deferred. A query may return no results when evidence is insufficient.

AI organization is limited to reviewing existing suggestions. If no result appears, switch to name search, clear filters, and check index coverage and source status.

## Controls and actions

| Feature | What you can do | Where to start |
| :--- | :--- | :--- |
| **Image and text** · Local model | Search with English or Chinese text, a PNG or JPEG up to 8 MiB and 2048 pixels per side, or both. Pick, drop or paste a reference without importing it. Find similar items from details. | Smart › Image · Ctrl+Shift+V |
| **View evidence and result groups** · Local model | Separate exact matches, alternatives, related items and uncertain results. Inspect the matching view or source preview. Expand without rerunning inference. Empty results are valid. | Results › Show suggestions |
| **Deep review** · Local model | Request one deeper search, add an exclusion description and inspect the evidence. Return to prior smart results while the query, access and index are valid. | Search mode › Deep |
