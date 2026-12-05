# Knowledge base articles

`29` operations generated for the `/articles` part of the API. Every method is declared on [`YouTrackClient`](Getting-Started#the-client-object) and on the [`IYouTrackApi`](Getting-Started#the-api-interface) interface.

Back to the [API reference index](API-Reference).

| Method | HTTP | Parameters | Returns |
| --- | --- | --- | --- |
| `GetArticlesAsync` | `GET /articles` | `fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `IReadOnlyList<Contracts.Article>` |
| `PostArticlesAsync` | `POST /articles` | `body: Contracts.Article`<br>`draftId: string?`<br>`muteUpdateNotifications: bool?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Contracts.Article` |
| `DeleteArticlesByIdAsync` | `DELETE /articles/{id}` | `id: string`<br>`cancellationToken: CancellationToken` | `void` |
| `GetArticlesByIdAsync` | `GET /articles/{id}` | `id: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Contracts.Article` |
| `PostArticlesByIdAsync` | `POST /articles/{id}` | `id: string`<br>`body: Contracts.Article`<br>`muteUpdateNotifications: bool?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Contracts.Article` |
| `GetArticlesByIdAttachmentsAsync` | `GET /articles/{id}/attachments` | `id: string`<br>`fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `IReadOnlyList<Contracts.ArticleAttachment>` |
| `PostArticlesByIdAttachmentsAsync` | `POST /articles/{id}/attachments` | `id: string`<br>`body: Contracts.ArticleAttachment`<br>`muteUpdateNotifications: bool?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Contracts.ArticleAttachment` |
| `DeleteArticlesByIdAttachmentsByArticleAttachmentIdAsync` | `DELETE /articles/{id}/attachments/{articleAttachmentId}` | `id: string`<br>`articleAttachmentId: string`<br>`cancellationToken: CancellationToken` | `void` |
| `GetArticlesByIdAttachmentsByArticleAttachmentIdAsync` | `GET /articles/{id}/attachments/{articleAttachmentId}` | `id: string`<br>`articleAttachmentId: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Contracts.ArticleAttachment` |
| `PostArticlesByIdAttachmentsByArticleAttachmentIdAsync` | `POST /articles/{id}/attachments/{articleAttachmentId}` | `id: string`<br>`articleAttachmentId: string`<br>`body: Contracts.ArticleAttachment`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Contracts.ArticleAttachment` |
| `GetArticlesByIdChildArticlesAsync` | `GET /articles/{id}/childArticles` | `id: string`<br>`fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `IReadOnlyList<Contracts.Article>` |
| `PostArticlesByIdChildArticlesAsync` | `POST /articles/{id}/childArticles` | `id: string`<br>`body: Contracts.Article`<br>`muteUpdateNotifications: bool?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Contracts.Article` |
| `DeleteArticlesByIdChildArticlesByArticleIdAsync` | `DELETE /articles/{id}/childArticles/{articleId}` | `id: string`<br>`articleId: string`<br>`cancellationToken: CancellationToken` | `void` |
| `GetArticlesByIdChildArticlesByArticleIdAsync` | `GET /articles/{id}/childArticles/{articleId}` | `id: string`<br>`articleId: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Contracts.Article` |
| `PostArticlesByIdChildArticlesByArticleIdAsync` | `POST /articles/{id}/childArticles/{articleId}` | `id: string`<br>`articleId: string`<br>`body: Contracts.Article`<br>`muteUpdateNotifications: bool?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Contracts.Article` |
| `GetArticlesByIdCommentsAsync` | `GET /articles/{id}/comments` | `id: string`<br>`fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `IReadOnlyList<Contracts.ArticleComment>` |
| `PostArticlesByIdCommentsAsync` | `POST /articles/{id}/comments` | `id: string`<br>`body: Contracts.ArticleComment`<br>`draftId: string?`<br>`muteUpdateNotifications: bool?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Contracts.ArticleComment` |
| `DeleteArticlesByIdCommentsByArticleCommentIdAsync` | `DELETE /articles/{id}/comments/{articleCommentId}` | `id: string`<br>`articleCommentId: string`<br>`cancellationToken: CancellationToken` | `void` |
| `GetArticlesByIdCommentsByArticleCommentIdAsync` | `GET /articles/{id}/comments/{articleCommentId}` | `id: string`<br>`articleCommentId: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Contracts.ArticleComment` |
| `PostArticlesByIdCommentsByArticleCommentIdAsync` | `POST /articles/{id}/comments/{articleCommentId}` | `id: string`<br>`articleCommentId: string`<br>`body: Contracts.ArticleComment`<br>`muteUpdateNotifications: bool?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Contracts.ArticleComment` |
| `GetArticlesByIdCommentsByArticleCommentIdReactionsAsync` | `GET /articles/{id}/comments/{articleCommentId}/reactions` | `id: string`<br>`articleCommentId: string`<br>`fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `IReadOnlyList<Contracts.Reaction>` |
| `PostArticlesByIdCommentsByArticleCommentIdReactionsAsync` | `POST /articles/{id}/comments/{articleCommentId}/reactions` | `id: string`<br>`articleCommentId: string`<br>`body: Contracts.Reaction`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Contracts.Reaction` |
| `DeleteArticlesByIdCommentsByArticleCommentIdReactionsByReactionIdAsync` | `DELETE /articles/{id}/comments/{articleCommentId}/reactions/{reactionId}` | `id: string`<br>`articleCommentId: string`<br>`reactionId: string`<br>`cancellationToken: CancellationToken` | `void` |
| `GetArticlesByIdCommentsByArticleCommentIdReactionsByReactionIdAsync` | `GET /articles/{id}/comments/{articleCommentId}/reactions/{reactionId}` | `id: string`<br>`articleCommentId: string`<br>`reactionId: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Contracts.Reaction` |
| `GetArticlesByIdParentArticleAsync` | `GET /articles/{id}/parentArticle` | `id: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Contracts.Article` |
| `GetArticlesByIdTagsAsync` | `GET /articles/{id}/tags` | `id: string`<br>`fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `IReadOnlyList<Contracts.Tag>` |
| `PostArticlesByIdTagsAsync` | `POST /articles/{id}/tags` | `id: string`<br>`body: Contracts.Tag`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Contracts.Tag` |
| `DeleteArticlesByIdTagsByTagIdAsync` | `DELETE /articles/{id}/tags/{tagId}` | `id: string`<br>`tagId: string`<br>`cancellationToken: CancellationToken` | `void` |
| `GetArticlesByIdTagsByTagIdAsync` | `GET /articles/{id}/tags/{tagId}` | `id: string`<br>`tagId: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Contracts.Tag` |

Omit `fields` to use the selector embedded from the spec; pass your own to request a narrower or wider payload. `skip` and `top` are sent as `$skip` and `$top`, and only when set.
