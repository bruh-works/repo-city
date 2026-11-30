// Repo City's sound in a browser (Nov 30, the user's phone test; WebSound.cs). A browser keeps a page silent until the
// player's first tap, click or key, and holds a film with sound until a tap of its own. Unity's web player wakes both on
// a press (touchstart, mousedown); a browser may count only a touch's end, a click or a key as the player's own, so the
// game listens for those too. And the game asks whether its sound is running, and whether a film waits for a tap.
mergeInto(LibraryManager.library, {

  // 1 when the game's sound is running, 0 while the browser still holds it.
  RepoCitySoundRunning__deps: ['$WEBAudio'],
  RepoCitySoundRunning: function () {
    var c = WEBAudio.audioContext;
    return c && c.state === 'running' ? 1 : 0;
  },

  // 1 while a film waits for a tap before it plays (the browser wouldn't start it by itself).
  RepoCityFilmHeld__deps: ['$jsVideoPendingBlockedVideos'],
  RepoCityFilmHeld: function () {
    for (var k in jsVideoPendingBlockedVideos) if (jsVideoPendingBlockedVideos.hasOwnProperty(k)) return 1;
    return 0;
  },

  // From now on a touch's end, a click or a key wakes the sound, and a film waiting for a tap (listening once is enough).
  RepoCitySoundListen__deps: ['$WEBAudio', '$jsVideoPendingBlockedVideos', '$jsVideoAttemptToPlayBlockedVideos'],
  RepoCitySoundListen: function () {
    if (typeof window === 'undefined' || window.repoCitySoundWake) return;
    var wake = function () {
      var c = WEBAudio.audioContext;
      if (c && c.state !== 'running' && c.state !== 'closed') c.resume().catch(function () { });
      for (var k in jsVideoPendingBlockedVideos)
        if (jsVideoPendingBlockedVideos.hasOwnProperty(k)) { jsVideoAttemptToPlayBlockedVideos(); break; }
    };
    window.repoCitySoundWake = wake;
    ['touchend', 'pointerup', 'click', 'keydown'].forEach(function (type) { window.addEventListener(type, wake, true); });
  }
});
