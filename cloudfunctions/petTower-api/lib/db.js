const tcb = require('@cloudbase/node-sdk');
const { getCollectionName } = require('./config');

let app = null;

function getApp() {
  if (app) return app;
  app = tcb.init({
    env: process.env.TCB_ENV || tcb.SYMBOL_CURRENT_ENV,
  });
  return app;
}

function getDb() {
  return getApp().database();
}

function getCollection(platform) {
  return getDb().collection(getCollectionName('playerData', platform));
}

function getRankCollection(platform) {
  return getDb().collection(getCollectionName('towerRank', platform));
}

function getMultiRankCollection(platform) {
  return getDb().collection(getCollectionName('rank', platform));
}

function getRankLikesCollection(platform) {
  return getDb().collection(getCollectionName('rankLikes', platform));
}

module.exports = {
  getApp,
  getDb,
  getCollection,
  getRankCollection,
  getMultiRankCollection,
  getRankLikesCollection,
};
