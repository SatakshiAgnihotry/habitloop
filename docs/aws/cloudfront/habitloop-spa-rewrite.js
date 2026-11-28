// CloudFront Function (runtime cloudfront-js-2.0), viewer request, DEFAULT behaviour (S3) only.
// The SvelteKit site is a single-page app: /dashboard, /challenges/<id> ... are not files in S3.
// Any path whose last part has no file extension is served /index.html, and the app's router shows the page.
// /api/* never reaches this function (it has its own behaviour), so API 403/404 answers stay as they are.
function handler(event) {
    var request = event.request;
    var uri = request.uri;
    var last = uri.substring(uri.lastIndexOf('/') + 1);
    if (last.indexOf('.') === -1) {
        request.uri = '/index.html';
    }
    return request;
}
