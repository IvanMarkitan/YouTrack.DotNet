# Knowledge base articles

`29` operations generated for the `/articles` part of the API. Every method is declared on [`YouTrackClient`](Getting-Started#the-client-object) and on the [`IYouTrackApi`](Getting-Started#the-api-interface) interface.

Back to the [API reference index](API-Reference).

| Method | HTTP | Parameters | Returns |
| --- | --- | --- | --- |
| `GetArticlesAsync` | `GET /articles` | `fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `IReadOnlyList<Article>` |
| `PostArticlesAsync` | `POST /articles` | `body: Article`<br>`draftId: string?`<br>`muteUpdateNotifications: bool?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Article` |
| `GetArticlesByIdAsync` | `GET /articles/{id}` | `id: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Article` |
| `PostArticlesByIdAsync` | `POST /articles/{id}` | `id: string`<br>`body: Article`<br>`muteUpdateNotifications: bool?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Article` |
| `DeleteArticlesByIdAsync` | `DELETE /articles/{id}` | `id: string`<br>`cancellationToken: CancellationToken` | `void` |
| `GetArticlesByIdAttachmentsAsync` | `GET /articles/{id}/attachments` | `id: string`<br>`fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `IReadOnlyList<ArticleAttachment>` |
| `PostArticlesByIdAttachmentsAsync` | `POST /articles/{id}/attachments` | `id: string`<br>`body: ArticleAttachment`<br>`muteUpdateNotifications: bool?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ArticleAttachment` |
| `GetArticlesByIdAttachmentsByArticleAttachmentIdAsync` | `GET /articles/{id}/attachments/{articleAttachmentId}` | `id: string`<br>`articleAttachmentId: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ArticleAttachment` |
| `PostArticlesByIdAttachmentsByArticleAttachmentIdAsync` | `POST /articles/{id}/attachments/{articleAttachmentId}` | `id: string`<br>`articleAttachmentId: string`<br>`body: ArticleAttachment`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ArticleAttachment` |
| `DeleteArticlesByIdAttachmentsByArticleAttachmentIdAsync` | `DELETE /articles/{id}/attachments/{articleAttachmentId}` | `id: string`<br>`articleAttachmentId: string`<br>`cancellationToken: CancellationToken` | `void` |
| `GetArticlesByIdChildArticlesAsync` | `GET /articles/{id}/childArticles` | `id: string`<br>`fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `IReadOnlyList<Article>` |
| `PostArticlesByIdChildArticlesAsync` | `POST /articles/{id}/childArticles` | `id: string`<br>`body: Article`<br>`muteUpdateNotifications: bool?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Article` |
| `GetArticlesByIdChildArticlesByArticleIdAsync` | `GET /articles/{id}/childArticles/{articleId}` | `id: string`<br>`articleId: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Article` |
| `PostArticlesByIdChildArticlesByArticleIdAsync` | `POST /articles/{id}/childArticles/{articleId}` | `id: string`<br>`articleId: string`<br>`body: Article`<br>`muteUpdateNotifications: bool?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Article` |
| `DeleteArticlesByIdChildArticlesByArticleIdAsync` | `DELETE /articles/{id}/childArticles/{articleId}` | `id: string`<br>`articleId: string`<br>`cancellationToken: CancellationToken` | `void` |
| `GetArticlesByIdCommentsAsync` | `GET /articles/{id}/comments` | `id: string`<br>`fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `IReadOnlyList<ArticleComment>` |
| `PostArticlesByIdCommentsAsync` | `POST /articles/{id}/comments` | `id: string`<br>`body: ArticleComment`<br>`draftId: string?`<br>`muteUpdateNotifications: bool?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ArticleComment` |
| `GetArticlesByIdCommentsByArticleCommentIdAsync` | `GET /articles/{id}/comments/{articleCommentId}` | `id: string`<br>`articleCommentId: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ArticleComment` |
| `PostArticlesByIdCommentsByArticleCommentIdAsync` | `POST /articles/{id}/comments/{articleCommentId}` | `id: string`<br>`articleCommentId: string`<br>`body: ArticleComment`<br>`muteUpdateNotifications: bool?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ArticleComment` |
| `DeleteArticlesByIdCommentsByArticleCommentIdAsync` | `DELETE /articles/{id}/comments/{articleCommentId}` | `id: string`<br>`articleCommentId: string`<br>`cancellationToken: CancellationToken` | `void` |
| `GetArticlesByIdCommentsByArticleCommentIdReactionsAsync` | `GET /articles/{id}/comments/{articleCommentId}/reactions` | `id: string`<br>`articleCommentId: string`<br>`fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `IReadOnlyList<Reaction>` |
| `PostArticlesByIdCommentsByArticleCommentIdReactionsAsync` | `POST /articles/{id}/comments/{articleCommentId}/reactions` | `id: string`<br>`articleCommentId: string`<br>`body: Reaction`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Reaction` |
| `GetArticlesByIdCommentsByArticleCommentIdReactionsByReactionIdAsync` | `GET /articles/{id}/comments/{articleCommentId}/reactions/{reactionId}` | `id: string`<br>`articleCommentId: string`<br>`reactionId: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Reaction` |
| `DeleteArticlesByIdCommentsByArticleCommentIdReactionsByReactionIdAsync` | `DELETE /articles/{id}/comments/{articleCommentId}/reactions/{reactionId}` | `id: string`<br>`articleCommentId: string`<br>`reactionId: string`<br>`cancellationToken: CancellationToken` | `void` |
| `GetArticlesByIdParentArticleAsync` | `GET /articles/{id}/parentArticle` | `id: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Article` |
| `GetArticlesByIdTagsAsync` | `GET /articles/{id}/tags` | `id: string`<br>`fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `IReadOnlyList<Tag>` |
| `PostArticlesByIdTagsAsync` | `POST /articles/{id}/tags` | `id: string`<br>`body: Tag`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Tag` |
| `GetArticlesByIdTagsByTagIdAsync` | `GET /articles/{id}/tags/{tagId}` | `id: string`<br>`tagId: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Tag` |
| `DeleteArticlesByIdTagsByTagIdAsync` | `DELETE /articles/{id}/tags/{tagId}` | `id: string`<br>`tagId: string`<br>`cancellationToken: CancellationToken` | `void` |

Omit `fields` to use the selector embedded from the spec; pass your own to request a narrower or wider payload. `skip` and `top` are sent as `$skip` and `$top`, and only when set.
