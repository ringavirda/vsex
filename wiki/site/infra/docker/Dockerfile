FROM nginx:alpine
RUN rm /etc/nginx/conf.d/default.conf
COPY infra/nginx/exwiki.conf /etc/nginx/conf.d/exwiki.conf
COPY apps/site/dist /usr/share/nginx/html
