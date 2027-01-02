import sqlite3, sys
c = sqlite3.connect(sys.argv[1])
names = [t for (t,) in c.execute("select name from sqlite_master where type='table' order by name")]
print(' '.join('%s=%d' % (t, c.execute('select count(*) from "%s"' % t).fetchone()[0]) for t in names))
