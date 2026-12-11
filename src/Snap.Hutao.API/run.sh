#!/bin/bash

imageName=snapapiimg
containerName=snapapi
http_port=5077
https_port=7077
version=1.0

oldContainer=`docker ps -a| grep ${containerName} | head -1|awk '{print $1}' `
echo Delete old container...
docker rm  $oldContainer -f
echo Delete success

echo start build...
docker build -t $imageName:$version -f Snap.Hutao.API/Dockerfile .

echo "HTTP port is $http_port, HTTPS port is $https_port"
docker run -d \
    -p $http_port:80 \
    -p $https_port:443 \
    --env-file .env \
    --name="$containerName-$version" \
    $imageName:$version 

echo "API deployed successfully!"
echo "Access URLs:"
echo "  HTTP:  http://localhost:$http_port"
echo "  HTTPS: https://localhost:$https_port"
